using System;
using System.Collections.Generic;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

using ConstantHandle = IKVM.ByteCode.ConstantHandle;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Dynamic call sites: invokedynamic calls the delegate that a bootstrap method has found for it.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The number of arguments that every bootstrap method gets: a lookup object, the name, and the type of the call site (JVMS 6.5).
    /// </summary>
    const int FixedBootstrapArgumentCount = 3;

    /// <summary>
    /// The number of the argument of a bootstrap method that gets the lookup object.
    /// </summary>
    const int BootstrapLookupArgument = 0;

    /// <summary>
    /// The number of the argument of a bootstrap method that gets the name in the constant for the call site.
    /// </summary>
    const int BootstrapNameArgument = 1;

    /// <summary>
    /// The number of the argument of a bootstrap method that gets the type of the call site.
    /// </summary>
    const int BootstrapTypeArgument = 2;

    /// <summary>
    /// The call sites of the method that is being written, by the index of their instruction. All copies of a fault handler share those of its
    /// instructions, so that the bootstrap method is only called once (JVMS 6.5).
    /// </summary>
    readonly Dictionary<int, CallSiteDefinition<TCilGenerator, TClrField, TClrMethod>> _callSites = [];

    /// <summary>
    /// Writes invokedynamic.
    /// </summary>
    /// <param name="index"></param>
    void CompileInvokeDynamic(int index)
    {
        var constant = _code[index].CallSite;
        ConvertArguments(index, GetParameterTypes(constant));

        // most of them create a lambda, for which a class can be created at once
        if (_context.EmitLambdaMetafactory(constant, _il))
            return;

        // the delegate has to be below the arguments
        var parameterTypes = GetParameterTypes(constant);
        var arguments = new TLocal[parameterTypes.Length];
        for (var i = arguments.Length - 1; i >= 0; i--)
        {
            arguments[i] = GetArgumentLocal(i, parameterTypes[i]);
            _il.Emit(ILOpCode.Stloc, arguments[i]);
        }

        var returnType = _context.GetReturnType(constant);
        var delegateType = _context.GetDelegateType(parameterTypes, returnType);
        if (!_callSites.TryGetValue(index, out var callSite))
        {
            callSite = DefineCallSite(constant, delegateType);
            _callSites.Add(index, callSite);
        }

        _il.Emit(ILOpCode.Ldsfld, callSite.Field);
        _il.Emit(ILOpCode.Call, callSite.GetTargetMethod);
        foreach (var argument in arguments)
            _il.Emit(ILOpCode.Ldloc, argument);

        EmitDelegateCall(_il, delegateType);
        ConvertResult(returnType);
    }

    /// <summary>
    /// Gets a local variable for an argument, in the form that it has in a signature.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    TLocal GetArgumentLocal(int index, TJvmType type) => GetSharedLocal(new(VariableOriginKind.CallSiteArgument, index), _context.TypeAsSignatureType(type));

    /// <summary>
    /// Creates a call site.
    /// </summary>
    /// <param name="constant">The constant for the call site.</param>
    /// <param name="delegateType">The delegate type of the target.</param>
    /// <returns></returns>
    CallSiteDefinition<TCilGenerator, TClrField, TClrMethod> DefineCallSite(InvokeDynamicConstantHandle constant, TClrType delegateType)
    {
        var callSite = _context.DefineCallSite(delegateType, _context.GetReturnType(constant));
        EmitBootstrapStub(callSite, constant, delegateType);
        _context.FinishMethod(callSite.StubGenerator);

        // the call site calls the stub at first
        var il = callSite.InitializerGenerator;
        il.Emit(ILOpCode.Ldnull);
        il.Emit(ILOpCode.Ldftn, callSite.Stub);
        il.Emit(ILOpCode.Newobj, _context.GetDelegateConstructor(delegateType));
        il.Emit(ILOpCode.Call, callSite.CreateMethod);
        il.Emit(ILOpCode.Stsfld, callSite.Field);
        il.Emit(ILOpCode.Ret);
        _context.FinishMethod(il);
        return callSite;
    }

    /// <summary>
    /// Writes the method that is called at first. It calls the bootstrap method, stores the target that this returns, and calls that.
    /// </summary>
    /// <param name="callSite"></param>
    /// <param name="constant">The constant for the call site.</param>
    /// <param name="delegateType"></param>
    void EmitBootstrapStub(in CallSiteDefinition<TCilGenerator, TClrField, TClrMethod> callSite, InvokeDynamicConstantHandle constant, TClrType delegateType)
    {
        var il = callSite.StubGenerator;
        var callSiteType = _context.TypeAsSignatureType(_context.LoadClass("java.lang.invoke.CallSite"));
        var result = il.DeclareLocal(callSiteType);
        var exception = il.DeclareLocal(_context.GetCoreType(CoreType.Exception));
        var end = il.DefineLabel();

        // every exception becomes the cause of a java.lang.BootstrapMethodError
        il.BeginExceptionBlock();
        if (TryEmitBootstrapCall(il, constant))
        {
            il.Emit(ILOpCode.Isinst, callSiteType);
            il.Emit(ILOpCode.Stloc, result);
        }

        il.Emit(ILOpCode.Leave, end);
        il.BeginCatchBlock(_context.GetCoreType(CoreType.Exception));
        il.Emit(ILOpCode.Stloc, exception);
        il.Emit(ILOpCode.Leave, end);
        il.EndExceptionBlock();
        il.MarkLabel(end);

        // store the target, or throw the exception
        il.Emit(ILOpCode.Ldsflda, callSite.Field);
        il.Emit(ILOpCode.Ldloc, result);
        il.Emit(ILOpCode.Ldloc, exception);
        if (HasUnloadableType(constant))
        {
            il.EmitLdstr(_context.GetConstantDescriptor(constant));
            _context.EmitCallerID(il, _isLambdaForm);
            il.Emit(ILOpCode.Call, _context.GetHelperMethod(GenericHelperMethod.DynamicLinkIndyCallSite, delegateType));
        }
        else
        {
            il.Emit(ILOpCode.Call, _context.GetHelperMethod(GenericHelperMethod.LinkIndyCallSite, delegateType));
        }

        // the stub has the parameters of the delegate, so nothing has to be packed
        il.Emit(ILOpCode.Ldsfld, callSite.Field);
        il.Emit(ILOpCode.Call, callSite.GetTargetMethod);
        for (var i = 0; i < callSite.StubParameterCount; i++)
            il.EmitLdarg(i);

        il.Emit(ILOpCode.Callvirt, _context.GetDelegateInvokeMethod(delegateType));
        il.Emit(ILOpCode.Ret);
    }

    #region Bootstrap method

    /// <summary>
    /// Writes the call of the bootstrap method. If it can't be called, what the JVM throws then is written instead.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant">The constant for the call site.</param>
    /// <returns>Whether the result of the bootstrap method is on the stack.</returns>
    bool TryEmitBootstrapCall(TCilGenerator il, InvokeDynamicConstantHandle constant)
    {
        var argumentCount = FixedBootstrapArgumentCount + _context.GetBootstrapArgumentCount(constant);
        if (argumentCount >= MaxArgumentSize)
        {
            EmitThrow(il, "java.lang.BootstrapMethodError", "too many bootstrap method arguments");
            return false;
        }

        var methodHandle = _context.GetBootstrapMethodHandle(constant);
        var kind = _context.GetMethodHandleKind(methodHandle);
        var reference = _context.GetMethodHandleReference(methodHandle);
        var canBeCalled = CanBeBootstrapMethod(kind, reference);
        var method = canBeCalled ? _context.GetMethod(reference) : default;

        // if there is something wrong with the method handle, loading it throws the right error
        if (_context.IsNil(method) || HasUnloadableType(method))
        {
            EmitMethodHandle(il, methodHandle);
            il.Emit(ILOpCode.Pop);
        }

        // a method that can't be found now is called through a stub, for which its descriptor is enough
        if (!canBeCalled || !TryEmitBootstrapArguments(il, constant, argumentCount, method, [.. _context.IsNil(method) ? GetParameterTypes(reference) : GetParameterTypes(method)]))
        {
            EmitThrow(il, "java.lang.invoke.WrongMethodTypeException");
            return false;
        }

        if (_context.IsNil(method))
            il.Emit(ILOpCode.Call, GetMethodStub(reference, kind, usesHostRights: false));
        else if (kind == MethodHandleKind.NewInvokeSpecial)
            _context.EmitNewobj(method, il);
        else
            _context.EmitCall(method, il);

        if (kind != MethodHandleKind.NewInvokeSpecial)
            EmitBootstrapResult(il, _context.IsNil(method) ? _context.GetReturnType(reference) : _context.GetReturnType(method));

        return true;
    }

    /// <summary>
    /// Writes the conversion of the result of a bootstrap method to an object. A number becomes null, because it can't be a call site.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="returnType"></param>
    void EmitBootstrapResult(TCilGenerator il, TJvmType returnType)
    {
        if (!_context.IsPrimitive(returnType))
        {
            EmitConversionFromSignature(il, returnType);
            return;
        }

        if (_types.GetVerificationType(returnType).Kind != JvmTypeKind.Void)
            il.Emit(ILOpCode.Pop);

        il.Emit(ILOpCode.Ldnull);
    }

    /// <summary>
    /// Gets whether a method handle is for a static method or a constructor. Only these two can be bootstrap methods (JVMS 4.7.23).
    /// </summary>
    /// <param name="kind"></param>
    /// <param name="reference">The constant that names the method. If the method can't be found now, it is what the method handle says.</param>
    /// <returns></returns>
    bool CanBeBootstrapMethod(MethodHandleKind kind, RefConstantHandle reference)
    {
        if (kind is not (MethodHandleKind.InvokeStatic or MethodHandleKind.NewInvokeSpecial))
            return false;

        var method = _context.GetMethod(reference);
        return _context.IsNil(method) || (kind == MethodHandleKind.InvokeStatic ? _context.IsStatic(method) : _context.IsConstructor(method));
    }

    #endregion

    #region Bootstrap arguments

    /// <summary>
    /// Writes the loads of all arguments of the bootstrap method.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant">The constant for the call site.</param>
    /// <param name="argumentCount"></param>
    /// <param name="method">The bootstrap method, or nil if it can't be found now.</param>
    /// <param name="parameterTypes"></param>
    /// <returns>Whether the number of arguments fits the method. If it doesn't, nothing is written.</returns>
    bool TryEmitBootstrapArguments(TCilGenerator il, InvokeDynamicConstantHandle constant, int argumentCount, TJvmMethod? method, TJvmType[] parameterTypes)
    {
        var hasArray = HasArgumentArray(method, parameterTypes);
        var singleCount = hasArray ? parameterTypes.Length - 1 : parameterTypes.Length;
        if (argumentCount < singleCount || argumentCount > singleCount && !hasArray)
            return false;

        for (var i = 0; i < singleCount; i++)
        {
            EmitBootstrapArgument(il, constant, i, parameterTypes[i]);
            EmitConversionToSignature(il, parameterTypes[i]);
        }

        if (hasArray)
            EmitBootstrapArgumentArray(il, constant, singleCount, argumentCount, _types.GetComponentType(parameterTypes[singleCount]));

        return true;
    }

    /// <summary>
    /// Gets whether the last parameter of a bootstrap method is an array with all arguments that have no parameter of their own. Java calls that a
    /// method with a variable number of arguments.
    /// </summary>
    /// <param name="method">The method, or nil if it can't be found now.</param>
    /// <param name="parameterTypes"></param>
    /// <returns></returns>
    bool HasArgumentArray(TJvmMethod? method, TJvmType[] parameterTypes)
    {
        if (parameterTypes.Length == 0 || !_types.IsArray(parameterTypes[parameterTypes.Length - 1]))
            return false;

        // of a missing method only the signature is known. No argument is an array itself, so the parameter can't be meant for a single one
        if (!_context.IsNil(method) && !_context.IsVarArgs(method))
            return false;

        // nothing can be converted to a value type of .NET
        var componentType = _types.GetComponentType(parameterTypes[parameterTypes.Length - 1]);
        return _context.IsUnloadable(componentType) || !_context.IsNonPrimitiveValueType(componentType);
    }

    /// <summary>
    /// Writes the load of an array with arguments of the bootstrap method.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant">The constant for the call site.</param>
    /// <param name="start">The number of the first argument.</param>
    /// <param name="end">The number after the last one.</param>
    /// <param name="componentType"></param>
    void EmitBootstrapArgumentArray(TCilGenerator il, InvokeDynamicConstantHandle constant, int start, int end, TJvmType componentType)
    {
        il.EmitLdc_I4(end - start);
        EmitNewArray(il, componentType);
        for (var i = start; i < end; i++)
        {
            il.Emit(ILOpCode.Dup);
            il.EmitLdc_I4(i - start);
            EmitBootstrapArgument(il, constant, i, componentType);
            il.Emit(ILOpCode.Stelem, _context.TypeAsArrayType(componentType));
        }
    }

    /// <summary>
    /// Writes the load of an argument of the bootstrap method. It is converted like an argument of MethodHandle.invoke.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant">The constant for the call site.</param>
    /// <param name="index"></param>
    /// <param name="parameterType"></param>
    void EmitBootstrapArgument(TCilGenerator il, InvokeDynamicConstantHandle constant, int index, TJvmType parameterType)
    {
        var type = EmitBootstrapValue(il, constant, index);
        if (!_context.IsSameType(type, parameterType))
            EmitBootstrapConversion(il, type, parameterType);
    }

    /// <summary>
    /// Writes the load of an argument of the bootstrap method in its own type.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant">The constant for the call site.</param>
    /// <param name="index"></param>
    /// <returns>The type.</returns>
    TJvmType EmitBootstrapValue(TCilGenerator il, InvokeDynamicConstantHandle constant, int index)
    {
        switch (index)
        {
            // the lookup object has the access rights of the current class
            case BootstrapLookupArgument:
                var lookup = GetLibraryMethod("java.lang.invoke.MethodHandles", "lookup", "()Ljava.lang.invoke.MethodHandles$Lookup;");
                _context.EmitCallerID(il, _isLambdaForm);
                _context.EmitCall(lookup, il);
                return _context.GetReturnType(lookup);

            case BootstrapNameArgument:
                il.EmitLdstr(_context.GetConstantName(constant));
                return _context.TypeOfJavaLangString;

            case BootstrapTypeArgument:
                EmitCallSiteType(il, constant);
                return _context.TypeOfJavaLangInvokeMethodType;

            default:
                var argument = _context.GetBootstrapArgument(constant, index - FixedBootstrapArgumentCount);
                EmitConstant(il, argument);
                return GetConstantType(argument);
        }
    }

    /// <summary>
    /// Writes the load of the method type of a call site.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant">The constant for the call site.</param>
    void EmitCallSiteType(TCilGenerator il, InvokeDynamicConstantHandle constant)
    {
        if (!HasUnloadableType(constant))
        {
            il.Emit(ILOpCode.Call, _context.GetHelperMethod(GenericHelperMethod.LoadMethodType, _context.GetMethodTypeDelegate(constant)));
            return;
        }

        // this is only executed once, so the method type needn't be kept in a field
        il.Emit(ILOpCode.Ldloca, il.DeclareLocal(_context.TypeAsSignatureType(_context.TypeOfJavaLangInvokeMethodType)));
        EmitDynamicMethodType(il, constant);
    }

    /// <summary>
    /// Writes the conversion of an argument to the type of its parameter, or what throws the ClassCastException if there is none.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="type"></param>
    /// <param name="parameterType"></param>
    void EmitBootstrapConversion(TCilGenerator il, TJvmType type, TJvmType parameterType)
    {
        if (TryEmitWidening(il, _types.GetVerificationType(type).Kind, _types.GetVerificationType(parameterType).Kind))
            return;

        if (_context.IsPrimitive(type))
        {
            var (boxType, _) = GetBox(type);
            _context.EmitCall(GetLibraryMethod(boxType, "valueOf", "(" + _context.GetDescriptor(type) + ")" + _context.GetDescriptor(boxType)), il);
        }

        if (_context.IsPrimitive(parameterType))
        {
            // the cast throws, because no other conversion of a number is allowed
            var (boxType, unboxMethod) = GetBox(parameterType);
            il.Emit(ILOpCode.Castclass, _context.TypeAsBaseType(boxType));
            _context.EmitCallvirt(GetLibraryMethod(boxType, unboxMethod, "()" + _context.GetDescriptor(parameterType)), il);
        }
        else if (_context.IsUnloadable(parameterType))
        {
            EmitDynamicCast(il, parameterType);
        }
        else if (!_context.IsAssignableTo(type, parameterType))
        {
            _context.EmitCheckcast(parameterType, il);
        }
    }

    /// <summary>
    /// Writes the conversion of a number to a type that contains all values of its own type (JLS 5.1.2).
    /// </summary>
    /// <param name="il"></param>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <returns>Whether it is such a type.</returns>
    bool TryEmitWidening(TCilGenerator il, JvmTypeKind source, JvmTypeKind target)
    {
        switch (source, target)
        {
            case (JvmTypeKind.Int, JvmTypeKind.Long):
                il.Emit(ILOpCode.Conv_i8);
                return true;
            case (JvmTypeKind.Int, JvmTypeKind.Float):
                il.Emit(ILOpCode.Conv_r4);
                return true;
            case (JvmTypeKind.Long, JvmTypeKind.Float):
                il.Emit(ILOpCode.Call, _context.GetHelperMethod(HelperMethod.L2f));
                return true;
            case (JvmTypeKind.Int or JvmTypeKind.Long or JvmTypeKind.Float, JvmTypeKind.Double):
                il.Emit(ILOpCode.Conv_r8);
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Gets the type of a constant.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TJvmType GetConstantType(ConstantHandle constant) => constant.Kind switch
    {
        ConstantKind.Integer => _context.TypeOfInt,
        ConstantKind.Long => _context.TypeOfLong,
        ConstantKind.Float => _context.TypeOfFloat,
        ConstantKind.Double => _context.TypeOfDouble,
        ConstantKind.Class => _context.TypeOfJavaLangClass,
        ConstantKind.String => _context.IsLiveObject((StringConstantHandle)constant) ? _context.TypeOfJavaLangObject : _context.TypeOfJavaLangString,
        ConstantKind.MethodHandle => _context.TypeOfJavaLangInvokeMethodHandle,
        ConstantKind.MethodType => _context.TypeOfJavaLangInvokeMethodType,
        ConstantKind.Dynamic => _context.GetDynamicConstantType((DynamicConstantHandle)constant),
        _ => throw new InvalidOperationException(),
    };

    /// <summary>
    /// Gets the class for objects with a value of a primitive type, and the name of the method that gets the value.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    (TJvmType BoxType, string UnboxMethod) GetBox(TJvmType type)
    {
        var (boxName, unboxMethod) = _types.GetVerificationType(type).Kind switch
        {
            JvmTypeKind.Boolean => ("java.lang.Boolean", "booleanValue"),
            JvmTypeKind.Byte => ("java.lang.Byte", "byteValue"),
            JvmTypeKind.Char => ("java.lang.Character", "charValue"),
            JvmTypeKind.Short => ("java.lang.Short", "shortValue"),
            JvmTypeKind.Int => ("java.lang.Integer", "intValue"),
            JvmTypeKind.Long => ("java.lang.Long", "longValue"),
            JvmTypeKind.Float => ("java.lang.Float", "floatValue"),
            JvmTypeKind.Double => ("java.lang.Double", "doubleValue"),
            _ => throw new InvalidOperationException(),
        };

        return (_context.LoadClass(boxName), unboxMethod);
    }

    #endregion

}
