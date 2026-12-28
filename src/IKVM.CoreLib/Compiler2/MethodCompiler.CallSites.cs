using System;
using System.Collections.Generic;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;

using ConstantHandle = IKVM.ByteCode.ConstantHandle;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Dynamic call sites: invokedynamic calls the delegate that a bootstrap method has found for it.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The number of arguments that every bootstrap method gets: a lookup object, the name, and the type of the call site (JVMS 6.5).
    /// </summary>
    const int FixedBootstrapArgumentCount = 3;

    /// <summary>
    /// The call sites of the method that is being compiled, by the index of their instruction. All copies of a fault handler share those of its
    /// instructions, so that the bootstrap method is only called once (JVMS 6.5).
    /// </summary>
    readonly Dictionary<int, IndyCallSiteDefinition<TClrField, TClrMethod>> _callSites = [];

    /// <summary>
    /// Writes invokedynamic.
    /// </summary>
    /// <param name="index"></param>
    void CompileInvokeDynamic(int index)
    {
        var handle = new InvokeDynamicConstantHandle((ushort)_code[index].ConstantIndex);
        var callSite = _classFile.GetInvokeDynamic(handle);
        var parameterTypes = callSite.GetArgTypes();
        ConvertArguments(index, parameterTypes);

        // most of them create a lambda, for which a class can be created at once
        if (_compilingClass.EmitLambdaMetafactory(_il, handle))
            return;

        // the delegate has to be below the arguments
        var arguments = new TLocal[parameterTypes.Length];
        for (var i = arguments.Length - 1; i >= 0; i--)
        {
            arguments[i] = GetArgumentLocal(i, parameterTypes[i]);
            _il.Emit(ILOpCode.Stloc, arguments[i]);
        }

        var delegateType = _system.CreateMethodHandleDelegateType(parameterTypes, callSite.GetRetType());
        if (!_callSites.TryGetValue(index, out var definition))
        {
            definition = _compilingClass.DefineIndyCallSite(delegateType, callSite.GetRetType(), (il, site) => EmitBootstrapStub(il, site, callSite, delegateType));
            _callSites.Add(index, definition);
        }

        _il.Emit(ILOpCode.Ldsfld, definition.Field);
        _il.Emit(ILOpCode.Call, definition.GetTargetMethod);
        foreach (var argument in arguments)
            _il.Emit(ILOpCode.Ldloc, argument);

        EmitDelegateCall(_il, delegateType);
        ConvertResult(callSite.GetRetType());
    }

    /// <summary>
    /// Gets a local variable for an argument, in the form that it has in a signature.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    TLocal GetArgumentLocal(int index, TJvmType type) => GetSharedLocal(new(VariableOriginKind.CallSiteArgument, index), _system.TypeAsSignatureType(type));

    /// <summary>
    /// Writes the method that is called at first. It calls the bootstrap method, stores the target that this returns, and calls that.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="site"></param>
    /// <param name="callSite"></param>
    /// <param name="delegateType"></param>
    void EmitBootstrapStub(TCodeEmitter il, IndyCallSiteDefinition<TClrField, TClrMethod> site, ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> callSite, TClrType delegateType)
    {
        var callSiteType = _system.TypeAsSignatureType(_system.LoadClassCritical("java.lang.invoke.CallSite"));
        var result = il.DeclareLocal(callSiteType);
        var exception = il.DeclareLocal(_system.GetCoreType(CoreType.Exception));
        var end = il.DefineLabel();

        // every exception becomes the cause of a java.lang.BootstrapMethodError
        il.BeginExceptionBlock();
        if (TryEmitBootstrapCall(il, callSite))
        {
            il.Emit(ILOpCode.Isinst, callSiteType);
            il.Emit(ILOpCode.Stloc, result);
        }

        il.Emit(ILOpCode.Leave, end);
        il.BeginCatchBlock(_system.GetCoreType(CoreType.Exception));
        il.Emit(ILOpCode.Stloc, exception);
        il.Emit(ILOpCode.Leave, end);
        il.EndExceptionBlock();
        il.MarkLabel(end);

        // store the target, or throw the exception
        il.Emit(ILOpCode.Ldsflda, site.Field);
        il.Emit(ILOpCode.Ldloc, result);
        il.Emit(ILOpCode.Ldloc, exception);
        if (HasUnloadableType(callSite.GetArgTypes(), callSite.GetRetType()))
        {
            il.EmitLdstr(callSite.Signature);
            _compilingClass.EmitCallerID(il, _isLambdaForm);
            il.Emit(ILOpCode.Call, _system.GetHelperMethod(GenericHelperMethod.DynamicLinkIndyCallSite, delegateType));
        }
        else
        {
            il.Emit(ILOpCode.Call, _system.GetHelperMethod(GenericHelperMethod.LinkIndyCallSite, delegateType));
        }

        // the stub has the parameters of the delegate, so nothing has to be packed
        il.Emit(ILOpCode.Ldsfld, site.Field);
        il.Emit(ILOpCode.Call, site.GetTargetMethod);
        for (var i = 0; i < site.StubParameterCount; i++)
            il.EmitLdarg(i);

        il.Emit(ILOpCode.Callvirt, _system.GetDelegateInvokeMethod(delegateType));
        il.Emit(ILOpCode.Ret);
    }

    #region Bootstrap method

    /// <summary>
    /// Writes the call of the bootstrap method. If it can't be called, what the JVM throws then is written instead.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="callSite"></param>
    /// <returns>Whether the result of the bootstrap method is on the stack.</returns>
    bool TryEmitBootstrapCall(TCodeEmitter il, ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> callSite)
    {
        var bootstrapMethod = _classFile.GetBootstrapMethod(callSite.BootstrapMethod);
        var argumentCount = FixedBootstrapArgumentCount + bootstrapMethod.Arguments.Count;
        if (argumentCount >= MaxArgumentSize)
        {
            EmitThrow(il, "java.lang.BootstrapMethodError", "too many bootstrap method arguments");
            return false;
        }

        var handle = _classFile.GetConstantPoolConstantMethodHandle(bootstrapMethod.Method);
        var method = handle.Member as TJvmMethod;
        var reference = handle.MemberConstantPoolItem as ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>;

        // if there is something wrong with the method handle, loading it throws the right error
        var canBeCalled = CanBeBootstrapMethod(handle.Kind, method);
        if (!canBeCalled || method == null || HasUnloadableType(_system.GetParameters(method), _system.GetReturnType(method)))
        {
            EmitMethodHandle(il, bootstrapMethod.Method);
            il.Emit(ILOpCode.Pop);
        }

        // a method that can't be found now is called through a stub, if the constant names a method at all
        var parameterTypes = method != null ? _system.GetParameters(method) : reference?.GetArgTypes();
        if (!canBeCalled || parameterTypes == null || !TryEmitBootstrapArguments(il, callSite, argumentCount, parameterTypes, HasArgumentArray(method, parameterTypes)))
        {
            EmitThrow(il, "java.lang.invoke.WrongMethodTypeException");
            return false;
        }

        if (method == null)
            il.Emit(ILOpCode.Call, GetMethodStub(bootstrapMethod.Method.Slot, reference!, handle.Kind, usesHostRights: false));
        else if (_system.IsConstructor(method))
            _system.EmitNewobj(method, il);
        else
            _system.EmitCall(method, il);

        if (handle.Kind != MethodHandleKind.NewInvokeSpecial)
            EmitBootstrapResult(il, method != null ? _system.GetReturnType(method) : reference!.GetRetType()!);

        return true;
    }

    /// <summary>
    /// Writes what makes an object of the result of a bootstrap method. If the result is none, it becomes null, because it can't be a call site.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="returnType"></param>
    void EmitBootstrapResult(TCodeEmitter il, TJvmType returnType)
    {
        if (!_system.IsPrimitive(returnType))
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
    /// <param name="method">The method, or <c>null</c> if it can't be found now.</param>
    /// <returns></returns>
    bool CanBeBootstrapMethod(MethodHandleKind kind, TJvmMethod? method) => kind switch
    {
        MethodHandleKind.InvokeStatic => method == null || _system.IsStatic(method),
        MethodHandleKind.NewInvokeSpecial => method == null || _system.IsConstructor(method),
        _ => false,
    };

    #endregion

    #region Bootstrap arguments

    /// <summary>
    /// Writes the loads of all arguments of the bootstrap method.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="callSite"></param>
    /// <param name="argumentCount"></param>
    /// <param name="parameterTypes"></param>
    /// <param name="hasArray">Whether the last parameter is an array with all arguments that have no parameter of their own.</param>
    /// <returns>Whether the number of arguments fits the method. If it doesn't, nothing is written.</returns>
    bool TryEmitBootstrapArguments(TCodeEmitter il, ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> callSite, int argumentCount, TJvmType[] parameterTypes, bool hasArray)
    {
        var singleCount = hasArray ? parameterTypes.Length - 1 : parameterTypes.Length;
        if (argumentCount < singleCount || argumentCount > singleCount && !hasArray)
            return false;

        for (var i = 0; i < singleCount; i++)
        {
            EmitBootstrapArgument(il, callSite, i, parameterTypes[i]);
            EmitConversionToSignature(il, parameterTypes[i]);
        }

        if (hasArray)
            EmitBootstrapArgumentArray(il, callSite, singleCount, argumentCount, _types.GetComponentType(parameterTypes[singleCount]));

        return true;
    }

    /// <summary>
    /// Gets whether the last parameter of a bootstrap method is an array with all arguments that have no parameter of their own. Java calls that a
    /// method with a variable number of arguments.
    /// </summary>
    /// <param name="method">The method, or <c>null</c> if it can't be found now.</param>
    /// <param name="parameterTypes"></param>
    /// <returns></returns>
    bool HasArgumentArray(TJvmMethod? method, TJvmType[] parameterTypes)
    {
        if (parameterTypes.Length == 0 || !_types.IsArray(parameterTypes[parameterTypes.Length - 1]))
            return false;

        // of a missing method only the signature is known. No argument is an array itself, so the parameter can't be meant for a single one
        if (method != null && !_system.IsVarArgs(method))
            return false;

        // nothing can be converted to a value type of .NET
        var componentType = _types.GetComponentType(parameterTypes[parameterTypes.Length - 1]);
        return _system.IsUnloadable(componentType) || !_system.IsNonPrimitiveValueType(componentType);
    }

    /// <summary>
    /// Writes the load of an array with arguments of the bootstrap method.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="callSite"></param>
    /// <param name="start">The number of the first argument.</param>
    /// <param name="end">The number after the last one.</param>
    /// <param name="componentType"></param>
    void EmitBootstrapArgumentArray(TCodeEmitter il, ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> callSite, int start, int end, TJvmType componentType)
    {
        il.EmitLdc_I4(end - start);
        EmitNewArray(il, componentType);
        for (var i = start; i < end; i++)
        {
            il.Emit(ILOpCode.Dup);
            il.EmitLdc_I4(i - start);
            EmitBootstrapArgument(il, callSite, i, componentType);
            il.Emit(ILOpCode.Stelem, _system.TypeAsArrayType(componentType));
        }
    }

    /// <summary>
    /// Writes the load of an argument of the bootstrap method. It is converted like an argument of MethodHandle.invoke.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="callSite"></param>
    /// <param name="index"></param>
    /// <param name="parameterType"></param>
    void EmitBootstrapArgument(TCodeEmitter il, ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> callSite, int index, TJvmType parameterType)
    {
        var type = EmitBootstrapValue(il, callSite, index);
        if (!_system.IsSameType(type, parameterType))
            EmitBootstrapConversion(il, type, parameterType);
    }

    /// <summary>
    /// Writes the load of an argument of the bootstrap method in its own type.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="callSite"></param>
    /// <param name="index"></param>
    /// <returns>The type.</returns>
    TJvmType EmitBootstrapValue(TCodeEmitter il, ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> callSite, int index)
    {
        switch (index)
        {
            // the lookup object has the access rights of the current class
            case 0:
                var lookup = GetLinkedMethod("java.lang.invoke.MethodHandles", "lookup", "()Ljava.lang.invoke.MethodHandles$Lookup;");
                _compilingClass.EmitCallerID(il, _isLambdaForm);
                _system.EmitCall(lookup, il);
                return _system.GetReturnType(lookup);

            case 1:
                il.EmitLdstr(callSite.Name);
                return _system.TypeOfJavaLangString;

            case 2:
                EmitCallSiteType(il, callSite);
                return _system.TypeOfJavaLangInvokeMethodType;

            default:
                var constant = _classFile.GetBootstrapMethod(callSite.BootstrapMethod).Arguments[index - FixedBootstrapArgumentCount];
                EmitConstant(il, constant);
                return GetConstantType(constant);
        }
    }

    /// <summary>
    /// Writes the load of the method type of a call site.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="callSite"></param>
    void EmitCallSiteType(TCodeEmitter il, ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> callSite)
    {
        if (!HasUnloadableType(callSite.GetArgTypes(), callSite.GetRetType()))
        {
            il.Emit(ILOpCode.Call, _system.GetHelperMethod(GenericHelperMethod.LoadMethodType, _system.CreateDelegateTypeForLoadConstant(callSite.GetArgTypes(), callSite.GetRetType())));
            return;
        }

        // this is only executed once, so the method type needn't be kept in a field
        il.Emit(ILOpCode.Ldloca, il.DeclareLocal(_system.TypeAsSignatureType(_system.TypeOfJavaLangInvokeMethodType)));
        EmitDynamicMethodType(il, callSite.Signature);
    }

    /// <summary>
    /// Writes the conversion of an argument to the type of its parameter, or what throws the ClassCastException if there is none.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="type"></param>
    /// <param name="parameterType"></param>
    void EmitBootstrapConversion(TCodeEmitter il, TJvmType type, TJvmType parameterType)
    {
        if (TryEmitWidening(il, _types.GetVerificationType(type).Kind, _types.GetVerificationType(parameterType).Kind))
            return;

        if (_system.IsPrimitive(type))
        {
            var (boxType, _) = GetBox(type);
            _system.EmitCall(_system.GetMethod(boxType, "valueOf", "(" + _system.GetSignatureName(type) + ")" + _system.GetSignatureName(boxType), false)!, il);
        }

        if (_system.IsPrimitive(parameterType))
        {
            // the cast throws, because no other conversion of a number is allowed
            var (boxType, unboxMethod) = GetBox(parameterType);
            il.Emit(ILOpCode.Castclass, _system.TypeAsBaseType(boxType));
            _system.EmitCallvirt(_system.GetMethod(boxType, unboxMethod, "()" + _system.GetSignatureName(parameterType), false)!, il);
        }
        else if (_system.IsUnloadable(parameterType))
        {
            EmitDynamicCast(il, parameterType);
        }
        else if (!_system.IsAssignableTo(type, parameterType))
        {
            _system.EmitCheckcast(parameterType, il);
        }
    }

    /// <summary>
    /// Writes the conversion of a number to a type that contains all values of its own type (JLS 5.1.2).
    /// </summary>
    /// <param name="il"></param>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <returns>Whether it is such a type.</returns>
    bool TryEmitWidening(TCodeEmitter il, JvmTypeKind source, JvmTypeKind target)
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
                il.Emit(ILOpCode.Call, _system.GetHelperMethod(HelperMethod.L2f));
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
    TJvmType GetConstantType(ConstantHandle constant) => _classFile.GetConstantPoolConstantType(constant) switch
    {
        ConstantType.Integer => _system.TypeOfInt,
        ConstantType.Long => _system.TypeOfLong,
        ConstantType.Float => _system.TypeOfFloat,
        ConstantType.Double => _system.TypeOfDouble,
        ConstantType.Class => _system.TypeOfJavaLangClass,
        ConstantType.String => _system.TypeOfJavaLangString,
        ConstantType.MethodHandle => _system.TypeOfJavaLangInvokeMethodHandle,
        ConstantType.MethodType => _system.TypeOfJavaLangInvokeMethodType,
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

        return (_system.LoadClassCritical(boxName), unboxMethod);
    }

    #endregion

}
