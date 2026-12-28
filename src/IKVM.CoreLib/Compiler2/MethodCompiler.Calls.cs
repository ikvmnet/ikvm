using System;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Calls. The type system writes the instruction that calls a method, this file what is around it.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The highest number of units that the arguments of a method can take, with the object of an instance method. A long or a double takes
    /// two (JVMS 4.3.3).
    /// </summary>
    const int MaxArgumentSize = 255;

    /// <summary>
    /// The methods that map.xml has for calls in the method that is being compiled, or <c>null</c> if there are none.
    /// </summary>
    TJvmMethod[]? _replacedMethods;

    /// <summary>
    /// Gets the object that a method is called on. The arguments are above it on the stack.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="constant"></param>
    /// <returns></returns>
    OperandStackEntry<TJvmType> GetReceiver(int index, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant) => _analysis.GetIncomingStack(index)[constant.GetArgTypes()!.Length];

    /// <summary>
    /// Gets whether an instruction calls the constructor of an object that new has created. In .NET this call creates it.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="constant"></param>
    /// <returns></returns>
    bool CreatesObject(int index, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant) => constant.Name == StringConstants.INIT && _types.GetKind(GetReceiver(index, constant).Type) == JvmTypeKind.Uninitialized;

    /// <summary>
    /// Writes one of the instructions that invoke a method.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="isThrown">Whether the object that the instruction creates is an exception which the next instruction throws.</param>
    void CompileInvoke(int index, bool isThrown = false)
    {
        ref readonly var instruction = ref _code[index];
        var constant = _classFile.GetMethodref(instruction.ConstantIndex);
        var createsObject = CreatesObject(index, constant);
        if (FindReplacement(constant) is { } replacement)
        {
            CompileReplacedCall(index, constant, replacement, createsObject);
            return;
        }

        var type = constant.GetClassType()!;
        if (IsSignaturePolymorphic(constant, instruction.OpCode))
        {
            CompileMethodHandleCall(index, constant);
            return;
        }

        // a class that can't be loaded now may be there when the code is executed. But without its superclass, this class wouldn't have been
        // loaded either
        var isUnloadable = _system.IsUnloadable(type);
        if (isUnloadable && (!_options.BindsDynamically || instruction.OpCode == OpCode.InvokeSpecial && !createsObject))
        {
            EmitError(new(HardError.NoClassDefFoundError, _linker.GetName(type)));
            return;
        }

        var method = instruction.OpCode == OpCode.InvokeSpecial && !createsObject ? constant.GetMethodForInvokespecial() : constant.GetMethod();
        if (!isUnloadable && FindError(constant, method, instruction.OpCode) is { } error)
        {
            EmitError(error);
            return;
        }

        if (IsBoundDynamically(constant, method))
            CompileDynamicCall(index, constant, createsObject, usesHostRights: !isUnloadable && !IsAccessibleWithoutHostRights(method!, type));
        else if (createsObject)
            CompileObjectCreation(index, constant, method!, isThrown);
        else if (constant.Name == StringConstants.INIT)
            CompileConstructorCall(index, constant, method!);
        else
            CompileCall(index, constant, method!);
    }

    /// <summary>
    /// Writes the call of an ordinary method.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="constant"></param>
    /// <param name="method"></param>
    void CompileCall(int index, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, TJvmMethod method)
    {
        var parameterTypes = _system.GetParameters(method);
        if (_code[index].OpCode == OpCode.InvokeStatic)
        {
            ConvertArguments(index, parameterTypes);
            if (!TryCompileIntrinsic(index, method))
                EmitCall(method, isVirtual: false);

            return;
        }

        // the arrays of .NET have their own method for clone
        var receiver = GetReceiver(index, constant);
        if (_types.IsArray(receiver.Type) && _system.GetName(method) == StringConstants.CLONE && IsDeclaredByObject(method))
        {
            ConvertArguments(index, parameterTypes);
            _il.Emit(ILOpCode.Callvirt, _system.GetHelperMethod(HelperMethod.ArrayClone));
            return;
        }

        var isSpecial = _code[index].OpCode == OpCode.InvokeSpecial;
        if (_system.IsFinalizeOrClone(method))
            method = FindFinalizeOrClone(method, isSpecial || _analyzer.IsProtectedInOtherPackage(method, constant.GetClassType()!) ? _currentClass : constant.GetClassType()!);

        // callvirt throws an exception if the object is null, call doesn't. "This" is never null
        var needsNullCheck = isSpecial && !IsThis(receiver);

        // for a private method of a class callvirt does the same as call otherwise, so it can do the check
        var declaringType = _system.GetDeclaringType(method);
        var isVirtual = !isSpecial || needsNullCheck && _system.IsPrivate(method) && !_system.IsInterface(declaringType);
        var conversion = GetReceiverConversion(declaringType);
        var checksReceiver = conversion.Kind switch
        {
            ConversionKind.ToGhostAddress => isSpecial,     // the address is never null, so the object has to be checked before
            ConversionKind.Unbox => false,                  // throws the exception itself
            _ => needsNullCheck && !isVirtual,
        };

        ConvertArguments(index, parameterTypes, conversion, checksReceiver);
        if (!TryCompileIntrinsic(index, method))
            EmitCall(method, isVirtual);
    }

    /// <summary>
    /// Writes the instruction that calls a method, with what brings its result into the form that Java code works with.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="isVirtual">Whether the call throws an exception if the object is null.</param>
    void EmitCall(TJvmMethod method, bool isVirtual)
    {
        if (_system.HasCallerID(method))
            _compilingClass.EmitCallerID(_il, _isLambdaForm);

        if (isVirtual)
            _system.EmitCallvirt(method, _il);
        else
            _system.EmitCall(method, _il);

        ConvertResult(_system.GetReturnType(method));
    }

    /// <summary>
    /// Gets whether a method belongs to java.lang.Object itself.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsDeclaredByObject(TJvmMethod method) => _system.IsSameType(_system.GetDeclaringType(method), _system.TypeOfJavaLangObject);

    /// <summary>
    /// Gets what brings an object into the form that the methods of a type expect. Those of a value type need its address.
    /// </summary>
    /// <param name="declaringType"></param>
    /// <returns></returns>
    Conversion GetReceiverConversion(TJvmType declaringType) => _system.IsGhost(declaringType) ? new(ConversionKind.ToGhostAddress, declaringType)
        : _system.IsNonPrimitiveValueType(declaringType) ? new(ConversionKind.Unbox, declaringType)
        : default;

    /// <summary>
    /// Finds the method finalize or clone for the objects of a class. java.lang.Object, java.lang.Throwable, System.Object and System.Exception
    /// each have their own.
    /// </summary>
    /// <param name="method">The one that the constant names.</param>
    /// <param name="receiverType"></param>
    /// <returns></returns>
    TJvmMethod FindFinalizeOrClone(TJvmMethod method, TJvmType receiverType)
    {
        var declaringType = _system.IsAssignableTo(receiverType, _system.TypeOfCliSystemObject) ? _system.TypeOfCliSystemObject
            : _system.IsAssignableTo(receiverType, _system.TypeOfCliSystemException) ? _system.TypeOfCliSystemException
            : _system.IsAssignableTo(receiverType, _system.TypeOfJavaLangThrowable) ? _system.TypeOfJavaLangThrowable
            : _system.GetDeclaringType(method);

        return _system.IsSameType(declaringType, _system.GetDeclaringType(method)) ? method : _system.GetMethod(declaringType, _system.GetName(method), _system.GetSignature(method), true)!;
    }

    #region Method handles

    /// <summary>
    /// Gets whether a method accepts any arguments, so that the call says which ones it has (JVMS 2.9). Only some methods of
    /// java.lang.invoke.MethodHandle do.
    /// </summary>
    /// <param name="constant"></param>
    /// <param name="opCode"></param>
    /// <returns></returns>
    bool IsSignaturePolymorphic(ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, OpCode opCode)
    {
        var hasName = opCode switch
        {
            OpCode.InvokeVirtual => constant.Name is "invoke" or "invokeExact" or "invokeBasic",
            OpCode.InvokeStatic => constant.Name is "linkToVirtual" or "linkToStatic" or "linkToSpecial" or "linkToInterface" && IsInJavaLangInvoke(_currentClass),
            _ => false,
        };

        return hasName && _system.IsSameType(constant.GetClassType(), _system.TypeOfJavaLangInvokeMethodHandle);
    }

    /// <summary>
    /// Gets whether a class can use what java.lang.invoke only has for itself.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsInJavaLangInvoke(TJvmType type) => _system.IsPackageAccessibleFrom(_system.TypeOfJavaLangInvokeMethodHandle, type);

    /// <summary>
    /// Writes the call of a method of java.lang.invoke.MethodHandle that accepts any arguments.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="constant"></param>
    void CompileMethodHandleCall(int index, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant)
    {
        // the method handle is an argument, too
        var parameterTypes = constant.GetArgTypes()!;
        if (_types.GetArgumentSize(parameterTypes) >= MaxArgumentSize)
        {
            EmitError(new(HardError.LinkageError, "bad parameter count"));
            return;
        }

        ConvertArguments(index, parameterTypes);

        var method = _system.CreateMethodHandleMethod(_compilingClass, constant.Name, constant.Signature, constant.GetRetType()!, parameterTypes, _isLambdaForm);
        EmitCall(method, isVirtual: _code[index].OpCode != OpCode.InvokeStatic);
    }

    #endregion

    #region Replaced calls

    /// <summary>
    /// Finds the method that map.xml wants to be called instead of another one.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns><c>null</c> if the call isn't replaced.</returns>
    TJvmMethod? FindReplacement(ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant)
    {
        if (_replacedMethods == null)
            return null;

        // map.xml has the class that the constant names, even if a superclass declares the method
        foreach (var method in _replacedMethods)
        {
            if (_system.GetName(method) != constant.Name || _system.GetSignature(method) != constant.Signature || !_system.IsSameType(_system.GetDeclaringType(method), constant.GetClassType()))
                continue;

            _system.EnsureLinked(method, LoadMode.Link);
            return method;
        }

        return null;
    }

    /// <summary>
    /// Writes the call of a method that replaces another one.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="constant"></param>
    /// <param name="method"></param>
    /// <param name="createsObject"></param>
    void CompileReplacedCall(int index, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, TJvmMethod method, bool createsObject)
    {
        ConvertArguments(index, _system.GetParameters(method));
        if (createsObject)
        {
            _system.EmitNewobj(method, _il);
            StoreCreatedObject(index, constant);
            return;
        }

        EmitCall(method, isVirtual: _code[index].OpCode is OpCode.InvokeVirtual or OpCode.InvokeInterface);
        StoreInitializedThis(index, constant);
    }

    #endregion

    #region Intrinsics

    /// <summary>
    /// Writes what does the same as the call of a method, if there is something better for it. The arguments are on the stack.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="method"></param>
    /// <returns></returns>
    bool TryCompileIntrinsic(int index, TJvmMethod method)
    {
        if (!_system.IsIntrinsic(method) || !_system.EmitIntrinsic(method, _compilingClass, _il, _member, _classFile, GetArguments(index), IsExecutedOnce(index)))
            return false;

        Round(_types.GetVerificationType(_system.GetReturnType(method)));
        return true;
    }

    /// <summary>
    /// Gets whether an instruction can't be executed several times while the method runs, because nothing branches to an instruction before it.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsExecutedOnce(int index) => _analysis.MergePoints.IsEmpty || index < _analysis.MergePoints[0].InstructionIndex;

    /// <summary>
    /// Gets what is known about the arguments of a call. The object of an instance method or a constructor comes first.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    IntrinsicArgument<TJvmType>[] GetArguments(int index)
    {
        var stack = _analysis.GetIncomingStack(index);
        var parameterCount = _classFile.GetMethodref(_code[index].ConstantIndex).GetArgTypes()!.Length;
        var arguments = new IntrinsicArgument<TJvmType>[_code[index].OpCode == OpCode.InvokeStatic ? parameterCount : parameterCount + 1];
        for (var i = 0; i < arguments.Length; i++)
        {
            var entry = stack[arguments.Length - 1 - i];
            arguments[i] = new(entry.Type.IsObject ? _types.GetVerificationType(entry.Type.Type!) : entry.Type, GetProducer(entry));
        }

        return arguments;
    }

    #endregion

}
