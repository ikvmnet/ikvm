using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Calls. The context writes the instruction that calls a method, this file what is around it.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The highest number of units that the arguments of a method can take, with the object of an instance method. A long or a double takes
    /// two (JVMS 4.3.3).
    /// </summary>
    const int MaxArgumentSize = 255;

    /// <summary>
    /// Whether map.xml has methods that take the place of others where this method calls them.
    /// </summary>
    bool _hasReplacedMethods;

    /// <summary>
    /// Gets the object that a method is called on. The arguments are above it on the stack.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    OperandStackEntry<TJvmType> GetReceiver(int index) => _analysis.GetIncomingStack(index)[_context.GetParameterCount(_code[index].Method)];

    /// <summary>
    /// Gets whether an instruction calls a constructor. The decoder has made sure that only invokespecial does.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    bool InvokesConstructor(in JvmInstruction instruction) => instruction.OpCode == OpCode.InvokeSpecial && _context.GetConstantName(instruction.Method) == StringConstants.INIT;

    /// <summary>
    /// Gets whether an instruction calls the constructor of an object that new has created. In .NET this call creates it.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool CreatesObject(int index) => InvokesConstructor(_code[index]) && GetReceiver(index).Type.Kind == JvmTypeKind.Uninitialized;

    /// <summary>
    /// Gets whether the object that a method is called on is one of the host class, but not of the current class. The analyzer only allows that for
    /// invokespecial, in a class from Unsafe.defineAnonymousClass.
    /// </summary>
    /// <param name="receiver"></param>
    /// <returns></returns>
    bool IsObjectOfHostClass(in OperandStackEntry<TJvmType> receiver) => receiver.Type.IsObject && _types.GetAssignability(receiver.Type, _types.CurrentClass) == Assignability.NotAssignable;

    /// <summary>
    /// Gets the method that invokespecial calls. If the constant names a superclass, that is the method which the direct superclass has. But an object of
    /// the host class needn't be one of that superclass, and then it is the method that the constant names.
    /// </summary>
    /// <param name="index"></param>
    /// <returns>Nil if there is none.</returns>
    TJvmMethod? GetSpecialMethod(int index)
    {
        var constant = _code[index].Method;
        var method = _context.GetSpecialMethod(constant);
        var isMissing = !_context.IsNil(method) && IsObjectOfHostClass(GetReceiver(index)) && !_context.IsAssignableTo(_context.HostClass, _context.GetDeclaringType(method));
        return isMissing ? _context.GetMethod(constant) : method;
    }

    /// <summary>
    /// Writes one of the instructions that invoke a method.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="isThrown">Whether the object that the instruction creates is an exception which the next instruction throws.</param>
    void CompileInvoke(int index, bool isThrown = false)
    {
        ref readonly var instruction = ref _code[index];
        var constant = instruction.Method;
        var createsObject = CreatesObject(index);
        var replacement = _hasReplacedMethods ? _context.GetReplacement(_method, constant) : default;
        if (!_context.IsNil(replacement))
        {
            CompileReplacedCall(index, replacement, createsObject);
            return;
        }

        if (IsSignaturePolymorphic(instruction))
        {
            CompileMethodHandleCall(index);
            return;
        }

        var type = _context.GetClass(constant);
        var isSpecial = instruction.OpCode == OpCode.InvokeSpecial && !createsObject;
        if (_context.IsUnloadable(type))
        {
            // the class may be there when the code is executed. But without its superclass, this class wouldn't have been loaded either
            if (_context.BindsDynamically && !isSpecial)
                CompileDynamicCall(index, createsObject, usesHostRights: false);
            else
                EmitError(new(HardError.NoClassDefFoundError, _context.GetName(type)));

            return;
        }

        var found = isSpecial ? GetSpecialMethod(index) : _context.GetMethod(constant);
        if (FindMethodError(instruction, found, out var usesHostRights) is { } error)
        {
            EmitError(error);
            return;
        }

        // that there is none would have been an error
        var method = found!;
        if (usesHostRights || _context.IsDynamicOnly(method))
            CompileDynamicCall(index, createsObject, usesHostRights);
        else if (createsObject)
            CompileObjectCreation(index, method, isThrown);
        else if (InvokesConstructor(instruction))
            CompileConstructorCall(index, method);
        else
            CompileCall(index, method);
    }

    /// <summary>
    /// Writes the call of an ordinary method.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="method"></param>
    void CompileCall(int index, TJvmMethod method)
    {
        if (_code[index].OpCode == OpCode.InvokeStatic)
        {
            ConvertArguments(index, GetParameterTypes(method));
            if (!TryCompileIntrinsic(index, method))
                EmitCall(method, isVirtual: false);

            return;
        }

        // the arrays of .NET have their own method for clone
        var receiver = GetReceiver(index);
        if (_types.IsArray(receiver.Type) && _context.GetName(method) == StringConstants.CLONE && IsDeclaredByObject(method))
        {
            ConvertArguments(index, GetParameterTypes(method));
            _il.Emit(ILOpCode.Callvirt, _context.GetHelperMethod(HelperMethod.ArrayClone));
            return;
        }

        // since Java 11 invokeinterface also calls a private method, which no class can override (JVMS 5.4.6)
        var isSpecial = _code[index].OpCode == OpCode.InvokeSpecial || _code[index].OpCode == OpCode.InvokeInterface && _context.IsPrivate(method);
        if (_context.IsFinalizeOrClone(method))
        {
            var type = _context.GetClass(_code[index].Method);

            // .NET only lets the current class call the protected method that its own superclass has. On an object of the host class it does the same
            method = GetFinalizeOrClone(method, isSpecial || _context.IsProtectedInOtherPackage(method, type) ? _currentClass : type);
        }

        // callvirt throws an exception if the object is null, call doesn't. "This" is never null
        var needsNullCheck = isSpecial && !IsThis(receiver);

        // for a private method of a class callvirt does the same as call otherwise, so it can do the check
        var declaringType = _context.GetDeclaringType(method);
        var isVirtual = !isSpecial || needsNullCheck && _context.IsPrivate(method) && !_context.IsInterface(declaringType);
        var conversion = GetReceiverConversion(declaringType);
        var checksReceiver = conversion.Kind switch
        {
            ConversionKind.ToGhostAddress => isSpecial,     // the address is never null, so the object has to be checked before
            ConversionKind.Unbox => false,                  // throws the exception itself
            _ => needsNullCheck && !isVirtual,
        };

        ConvertArguments(index, GetParameterTypes(method), conversion, checksReceiver);
        if (!TryCompileIntrinsic(index, method))
            EmitCall(method, isVirtual);
    }

    /// <summary>
    /// Writes the call of a method, and the conversion of its result to the form that Java code works with.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="isVirtual">Whether the call throws an exception if the object is null.</param>
    void EmitCall(TJvmMethod method, bool isVirtual)
    {
        if (_context.HasCallerID(method))
            _context.EmitCallerID(_il, _isLambdaForm);

        if (isVirtual)
            _context.EmitCallvirt(method, _il);
        else
            _context.EmitCall(method, _il);

        ConvertResult(_context.GetReturnType(method));
    }

    /// <summary>
    /// Gets whether a method belongs to java.lang.Object itself.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsDeclaredByObject(TJvmMethod method) => _context.IsSameType(_context.GetDeclaringType(method), _context.TypeOfJavaLangObject);

    /// <summary>
    /// Gets the conversion of the object that a method of a type is called on. The methods of a value type need the address of the value.
    /// </summary>
    /// <param name="declaringType"></param>
    /// <returns></returns>
    Conversion GetReceiverConversion(TJvmType declaringType) => _context.IsGhost(declaringType) ? new(ConversionKind.ToGhostAddress, declaringType)
        : _context.IsNonPrimitiveValueType(declaringType) ? new(ConversionKind.Unbox, declaringType)
        : default;

    /// <summary>
    /// Gets the method finalize or clone for the objects of a class. java.lang.Object, java.lang.Throwable, System.Object and System.Exception
    /// each have their own.
    /// </summary>
    /// <param name="method">The one that the constant names.</param>
    /// <param name="receiverType"></param>
    /// <returns></returns>
    TJvmMethod GetFinalizeOrClone(TJvmMethod method, TJvmType receiverType)
    {
        var declaringType = _context.IsAssignableTo(receiverType, _context.TypeOfCliSystemObject) ? _context.TypeOfCliSystemObject
            : _context.IsAssignableTo(receiverType, _context.TypeOfCliSystemException) ? _context.TypeOfCliSystemException
            : _context.IsAssignableTo(receiverType, _context.TypeOfJavaLangThrowable) ? _context.TypeOfJavaLangThrowable
            : _context.GetDeclaringType(method);

        return _context.IsSameType(declaringType, _context.GetDeclaringType(method)) ? method : _context.GetMethod(declaringType, _context.GetName(method), _context.GetDescriptor(method), inherit: true)!;
    }

    #region Method handles

    /// <summary>
    /// Gets whether an instruction calls a method that accepts any arguments, so that the call says which ones it has (JVMS 2.9). Only some methods
    /// of java.lang.invoke.MethodHandle do.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    bool IsSignaturePolymorphic(in JvmInstruction instruction)
    {
        var name = _context.GetConstantName(instruction.Method);
        var hasName = instruction.OpCode switch
        {
            OpCode.InvokeVirtual => name is "invoke" or "invokeExact" or "invokeBasic",
            OpCode.InvokeStatic => name is "linkToVirtual" or "linkToStatic" or "linkToSpecial" or "linkToInterface" && _context.IsInJavaLangInvoke,
            _ => false,
        };

        return hasName && _context.IsSameType(_context.GetClass(instruction.Method), _context.TypeOfJavaLangInvokeMethodHandle);
    }

    /// <summary>
    /// Writes the call of a method of java.lang.invoke.MethodHandle that accepts any arguments.
    /// </summary>
    /// <param name="index"></param>
    void CompileMethodHandleCall(int index)
    {
        // the method handle is an argument, too
        var parameterTypes = GetParameterTypes(_code[index].Method);
        var size = 1;
        foreach (var type in parameterTypes)
            size += _types.GetVerificationType(type).Size;

        if (size > MaxArgumentSize)
        {
            EmitError(new(HardError.LinkageError, "bad parameter count"));
            return;
        }

        ConvertArguments(index, parameterTypes);
        EmitCall(_context.CreateMethodHandleMethod(_code[index].Method, _isLambdaForm), isVirtual: _code[index].OpCode != OpCode.InvokeStatic);
    }

    #endregion

    /// <summary>
    /// Writes the call of a method that map.xml wants to be called instead of another one.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="replacement"></param>
    /// <param name="createsObject"></param>
    void CompileReplacedCall(int index, TJvmMethod replacement, bool createsObject)
    {
        ConvertArguments(index, GetParameterTypes(replacement));
        if (createsObject)
        {
            _context.EmitNewobj(replacement, _il);
            StoreCreatedObject(index);
            return;
        }

        EmitCall(replacement, isVirtual: _code[index].OpCode is OpCode.InvokeVirtual or OpCode.InvokeInterface);
        StoreInitializedThis(index);
    }

    #region Intrinsics

    /// <summary>
    /// Writes the code that replaces the call of an intrinsic, if there is any for its arguments. These are on the stack.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="method"></param>
    /// <returns></returns>
    bool TryCompileIntrinsic(int index, TJvmMethod method)
    {
        if (!_context.IsIntrinsic(method) || GetArguments(index) is not { } arguments || !_context.EmitIntrinsic(method, _il, _method, arguments, _analysis.IsExecutedOnce(index)))
            return false;

        EmitRound(_context.GetKind(_context.GetReturnType(method)));
        return true;
    }

    /// <summary>
    /// Gets what is known about the arguments of the call of an intrinsic. The object of an instance method or a constructor comes first.
    /// </summary>
    /// <param name="index"></param>
    /// <returns>
    /// <c>null</c> if the class of an argument isn't certain. The code that replaces the call relies on it, and an argument for a parameter of type Object
    /// hasn't been checked.
    /// </returns>
    IntrinsicArgument<TJvmType>[]? GetArguments(int index)
    {
        var parameterCount = _context.GetParameterCount(_code[index].Method);
        var arguments = new IntrinsicArgument<TJvmType>[_code[index].OpCode == OpCode.InvokeStatic ? parameterCount : parameterCount + 1];
        var entries = GetEntries(_analysis.GetIncomingStack(index), arguments.Length);
        for (var i = 0; i < arguments.Length; i++)
        {
            var entry = entries[arguments.Length - 1 - i];
            if (entry.Type.IsUnchecked)
                return null;

            arguments[i] = new(entry.Type, _analysis.GetProducer(entry));
        }

        return arguments;
    }

    #endregion

}
