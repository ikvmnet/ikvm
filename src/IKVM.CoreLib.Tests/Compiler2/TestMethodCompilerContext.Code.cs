using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Threading;

using IKVM.ByteCode;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;
using IKVM.CoreLib.Tests.Linking;

using ConstantHandle = IKVM.ByteCode.ConstantHandle;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Which types and methods of .NET stand for those of Java, and the code that works with them. What the runtime would write for a type or a member is
/// as short as possible here, so that the listings show what the compiler does.
/// </summary>
sealed partial class TestMethodCompilerContext
{

    /// <summary>
    /// The highest number of parameters that a delegate has, as in the runtime.
    /// </summary>
    const int MaxDelegateParameterCount = 8;

    static readonly JavaClassLibrary s_library = JavaClassLibrary.Instance;

    #region .NET types of Java types

    /// <inheritdoc />
    public bool IsInSameAssembly(TestJavaType type) => settings.HasOneAssembly;

    /// <inheritdoc />
    public Type GetClrType(TestJavaType type) => s_library.GetClrType(type);

    /// <inheritdoc />
    public Type TypeAsSignatureType(TestJavaType type) => type.ElementType is { } elementType ? TypeAsArrayType(elementType).MakeArrayType() : GetClrType(type);

    /// <inheritdoc />
    public Type TypeAsLocalOrStackType(TestJavaType type) => IsGhost(type) || IsNonPrimitiveValueType(type) ? typeof(object) : TypeAsSignatureType(type);

    /// <inheritdoc />
    public Type TypeAsArrayType(TestJavaType type) => IsGhost(type) ? typeof(object) : TypeAsSignatureType(type);

    /// <inheritdoc />
    public Type TypeAsBaseType(TestJavaType type) => GetClrType(type);

    /// <inheritdoc />
    public Type TypeAsExceptionType(TestJavaType type) => GetClrType(type);

    /// <inheritdoc />
    public FieldInfo GetGhostRefField(TestJavaType type) => typeof(CharSequence).GetField(nameof(CharSequence.__ref))!;

    /// <inheritdoc />
    public Type GetDelegateType(ReadOnlySpan<TestJavaType> parameterTypes, TestJavaType returnType)
    {
        var clrTypes = TypesAsSignatureTypes(parameterTypes);
        if (clrTypes.Length > MaxDelegateParameterCount)
            clrTypes = [.. clrTypes.Take(clrTypes.Length - 2), typeof(ArgumentPack<,>).MakeGenericType(clrTypes[clrTypes.Length - 2], clrTypes[clrTypes.Length - 1])];

        return Expression.GetDelegateType([.. clrTypes, TypeAsSignatureType(returnType)]);
    }

    /// <inheritdoc />
    public Type GetMethodTypeDelegate(InvokeDynamicConstantHandle constant) => GetDelegateType(GetParameterTypes(constant), GetReturnType(constant));

    /// <summary>
    /// Gets the types of the parameters that a constant names.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    TestJavaType[] GetParameterTypes(ConstantHandle constant) => classFile.Constants.GetParameterTypes(constant);

    /// <summary>
    /// Gets what <see cref="TypeAsSignatureType"/> gets, for several types.
    /// </summary>
    /// <param name="types"></param>
    /// <returns></returns>
    Type[] TypesAsSignatureTypes(ReadOnlySpan<TestJavaType> types)
    {
        var clrTypes = new Type[types.Length];
        for (var i = 0; i < clrTypes.Length; i++)
            clrTypes[i] = TypeAsSignatureType(types[i]);

        return clrTypes;
    }

    #endregion

    #region Code for Java types

    /// <inheritdoc />
    public void EmitConvStackTypeToSignatureType(TestJavaType type, TestCodeGenerator il)
    {
        if (IsGhost(type))
            il.Emit(ILOpCode.Call, typeof(CharSequence).GetMethod(nameof(CharSequence.Cast))!);
        else if (IsNonPrimitiveValueType(type))
            il.Emit(ILOpCode.Unbox_any, GetClrType(type));
    }

    /// <inheritdoc />
    public void EmitConvSignatureTypeToStackType(TestJavaType type, TestCodeGenerator il)
    {
        if (type == TestTypes.PrimitiveByte)
            il.Emit(ILOpCode.Conv_i1);
        else if (IsGhost(type))
            il.Emit(ILOpCode.Call, typeof(CharSequence).GetMethod(nameof(CharSequence.GetObject))!);
        else if (IsNonPrimitiveValueType(type))
            il.Emit(ILOpCode.Box, GetClrType(type));
    }

    /// <inheritdoc />
    public void EmitCheckcast(TestJavaType type, TestCodeGenerator il)
    {
        if (IsGhost(type))
        {
            EmitConvStackTypeToSignatureType(type, il);
            EmitConvSignatureTypeToStackType(type, il);
        }
        else
        {
            il.Emit(ILOpCode.Castclass, TypeAsLocalOrStackType(type));
        }
    }

    /// <inheritdoc />
    public void EmitAssertType(TestJavaType type, TestCodeGenerator il) => il.Emit(ILOpCode.Call, typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.AssertType))!.MakeGenericMethod(TypeAsLocalOrStackType(type)));

    /// <inheritdoc />
    public void EmitInstanceOf(TestJavaType type, TestCodeGenerator il) => il.Emit(ILOpCode.Call, typeof(CharSequence).GetMethod(nameof(CharSequence.IsInstance))!);

    /// <inheritdoc />
    public void EmitBox(TestJavaType type, TestCodeGenerator il) => il.Emit(ILOpCode.Box, GetClrType(type));

    /// <inheritdoc />
    public void EmitUnbox(TestJavaType type, TestCodeGenerator il) => il.Emit(ILOpCode.Unbox_any, GetClrType(type));

    /// <inheritdoc />
    public void EmitClassLiteral(TestJavaType type, TestCodeGenerator il)
    {
        il.Emit(ILOpCode.Ldtoken, TypeAsSignatureType(type));
        il.Emit(ILOpCode.Call, GetHelperMethod(HelperMethod.GetTypeFromHandle));
    }

    /// <inheritdoc />
    public void EmitDynamicClassLiteral(TestJavaType type, TestCodeGenerator il, bool isLambdaForm)
    {
        il.EmitLdstr(type.Name);
        EmitCall(il, nameof(RuntimeMethods.GetDynamicClass));
    }

    /// <inheritdoc />
    public void EmitRunClassConstructor(TestJavaType type, TestCodeGenerator il)
    {
        if (GetClrType(type).TypeInitializer == null)
            return;

        il.Emit(ILOpCode.Ldtoken, GetClrType(type));
        EmitCall(il, nameof(RuntimeMethods.RunClassConstructor));
    }

    /// <inheritdoc />
    public void EmitThrow(TestJavaType type, TestCodeGenerator il, string? message)
    {
        // all errors have the same .NET type here
        il.EmitLdstr(message == null ? type.Name : $"{type.Name}: {message}");
        il.Emit(ILOpCode.Newobj, typeof(JavaError).GetConstructor([typeof(string)])!);
        il.Emit(ILOpCode.Throw);
    }

    /// <summary>
    /// Writes the call of a method of the runtime.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="name"></param>
    static void EmitCall(TestCodeGenerator il, string name) => il.Emit(ILOpCode.Call, typeof(RuntimeMethods).GetMethod(name)!);

    #endregion

    #region Fields

    /// <inheritdoc />
    public FieldAccessKind GetFieldAccessKind(TestJavaField field) => (field.AccessFlags & ClassFileAccessFlags.Volatile) == 0 ? FieldAccessKind.Instruction
        : field.FieldType == TestTypes.PrimitiveLong ? FieldAccessKind.Method
        : FieldAccessKind.VolatileInstruction;

    /// <inheritdoc />
    public void EmitGet(TestJavaField field, TestCodeGenerator il)
    {
        switch (GetFieldAccessKind(field))
        {
            case FieldAccessKind.Method:
                EmitCall(il, nameof(RuntimeMethods.getVolatileLong));
                return;
            case FieldAccessKind.VolatileInstruction:
                EmitMemoryBarrier(il);
                il.Emit(ILOpCode.Volatile);
                break;
        }

        il.Emit(IsStatic(field) ? ILOpCode.Ldsfld : ILOpCode.Ldfld, (FieldInfo)s_library.GetClrMember(field));
    }

    /// <inheritdoc />
    public void EmitSet(TestJavaField field, TestCodeGenerator il)
    {
        EmitSetWithoutBarrier(field, il);
        if (GetFieldAccessKind(field) == FieldAccessKind.VolatileInstruction)
            EmitMemoryBarrier(il);
    }

    /// <inheritdoc />
    public void EmitSetWithoutBarrier(TestJavaField field, TestCodeGenerator il)
    {
        switch (GetFieldAccessKind(field))
        {
            case FieldAccessKind.Method:
                EmitCall(il, nameof(RuntimeMethods.setVolatileLong));
                return;
            case FieldAccessKind.VolatileInstruction:
                il.Emit(ILOpCode.Volatile);
                break;
        }

        il.Emit(IsStatic(field) ? ILOpCode.Stsfld : ILOpCode.Stfld, (FieldInfo)s_library.GetClrMember(field));
    }

    /// <summary>
    /// Writes a memory barrier.
    /// </summary>
    /// <param name="il"></param>
    static void EmitMemoryBarrier(TestCodeGenerator il) => il.Emit(ILOpCode.Call, typeof(Thread).GetMethod(nameof(Thread.MemoryBarrier))!);

    #endregion

    #region Methods

    /// <inheritdoc />
    /// <remarks>
    /// A method of the class that is being compiled is a stub, which has none.
    /// </remarks>
    public bool HasCallerID(TestJavaMethod method) => GetClrMethod(method) is { DeclaringType: not TypeBuilder } clrMethod && clrMethod.GetParameters().Any(JavaClassLibrary.IsCallerID);

    /// <inheritdoc />
    public void EmitCall(TestJavaMethod method, TestCodeGenerator il) => il.Emit(ILOpCode.Call, GetClrMethod(method));

    /// <inheritdoc />
    public void EmitCallvirt(TestJavaMethod method, TestCodeGenerator il)
    {
        // a method of a value type can't be virtual, and some instance methods are static ones in .NET
        var clrMethod = GetClrMethod(method);
        il.Emit(clrMethod.IsStatic || clrMethod.DeclaringType!.IsValueType ? ILOpCode.Call : ILOpCode.Callvirt, clrMethod);
    }

    /// <inheritdoc />
    public void EmitNewobj(TestJavaMethod constructor, TestCodeGenerator il) => il.Emit(ILOpCode.Newobj, GetClrMethod(constructor));

    /// <inheritdoc />
    public bool IsIntrinsic(TestJavaMethod method) => GetClrMethod(method).DeclaringType == typeof(Unsafe);

    /// <summary>
    /// Writes the call of another method if the offset is known.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="il"></param>
    /// <param name="caller"></param>
    /// <param name="arguments"></param>
    /// <param name="isExecutedOnce"></param>
    /// <returns></returns>
    public bool EmitIntrinsic(TestJavaMethod method, TestCodeGenerator il, TestJvmClassMethod caller, IntrinsicArgument<TestJavaType>[] arguments, bool isExecutedOnce)
    {
        if (settings.IntrinsicMistake != null)
            throw settings.IntrinsicMistake;

        if (arguments[2].Producer is not { Int64Constant: not null })
            return false;

        EmitCall(il, method.Name == "getInt" ? isExecutedOnce ? nameof(RuntimeMethods.getIntOnce) : nameof(RuntimeMethods.getIntAtKnownOffset) : nameof(RuntimeMethods.getObjectAtKnownOffset));
        return true;
    }

    /// <summary>
    /// Gets the type of the components of the array that Unsafe.getObject is called with, if the offset is known.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="arguments"></param>
    /// <returns></returns>
    public TestJavaType? GetIntrinsicResultType(TestJavaMethod method, IntrinsicArgument<TestJavaType>[] arguments)
    {
        var isReplaced = method.Name == "getObject" && arguments[2].Producer is { Int64Constant: not null };
        return isReplaced && arguments[1].Type.IsObject ? arguments[1].Type.Type.ElementType : null;
    }

    /// <inheritdoc />
    public TestJavaMethod CreateMethodHandleMethod(RefConstantHandle constant, bool isLambdaForm)
    {
        var method = classFile.GetMethodref(constant);
        var parameterTypes = TypesAsSignatureTypes(GetParameterTypes(constant));
        var clrMethod = compilingClass!.DefineMethod(method.Name, TypeAsSignatureType(GetReturnType(constant)), method.Name.StartsWith("linkTo") ? parameterTypes : [typeof(Delegate), .. parameterTypes]);
        return s_library.CreateMethod(TestTypes.MethodHandle, method.Name, method.Signature, method.GetArgTypes()!, method.GetRetType()!, clrMethod);
    }

    /// <summary>
    /// Gets the .NET method that stands for a method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    static MethodBase GetClrMethod(TestJavaMethod method) => (MethodBase)s_library.GetClrMember(method);

    #endregion

    #region .NET

    /// <inheritdoc />
    public bool IsSameClrType(Type first, Type second) => first == second;

    /// <inheritdoc />
    public Type GetCoreType(CoreType type) => type switch
    {
        CoreType.Object => typeof(object),
        CoreType.Exception => typeof(Exception),
        CoreType.Array => typeof(Array),
        CoreType.Int32 => typeof(int),
        CoreType.Boolean => typeof(bool),
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    /// <inheritdoc />
    public MethodBase GetHelperMethod(HelperMethod method) => method switch
    {
        HelperMethod.KeepAlive => typeof(GC).GetMethod(nameof(GC.KeepAlive))!,
        HelperMethod.ObjectGetType => typeof(object).GetMethod(nameof(GetType))!,
        HelperMethod.ObjectToString => typeof(object).GetMethod(nameof(ToString))!,
        HelperMethod.GetTypeFromHandle => typeof(Type).GetMethod(nameof(Type.GetTypeFromHandle))!,
        HelperMethod.ArrayClone => typeof(Array).GetMethod(nameof(Array.Clone))!,
        HelperMethod.ArrayGetLength => typeof(Array).GetProperty(nameof(Array.Length))!.GetGetMethod()!,
        _ => typeof(RuntimeMethods).GetMethod(method.ToString()) ?? throw new NotSupportedException(method.ToString()),
    };

    /// <inheritdoc />
    public MethodBase GetHelperMethod(GenericHelperMethod method, Type typeArgument) => (typeof(RuntimeMethods).GetMethod(method.ToString()) ?? throw new NotSupportedException(method.ToString())).MakeGenericMethod(typeArgument);

    /// <inheritdoc />
    public Type MakeJaggedArrayType(Type elementType, int dimensionCount) => dimensionCount == 0 ? elementType : MakeJaggedArrayType(elementType, dimensionCount - 1).MakeArrayType();

    /// <inheritdoc />
    public MethodBase GetDelegateConstructor(Type delegateType) => delegateType.GetConstructors()[0];

    /// <inheritdoc />
    public MethodBase GetDelegateInvokeMethod(Type delegateType) => delegateType.GetMethod("Invoke")!;

    /// <inheritdoc />
    public MethodBase[] GetArgumentPackConstructors(Type delegateType)
    {
        var lastParameterType = GetDelegateInvokeMethod(delegateType).GetParameters().LastOrDefault()?.ParameterType;
        return lastParameterType is { IsGenericType: true } && lastParameterType.GetGenericTypeDefinition() == typeof(ArgumentPack<,>) ? [lastParameterType.GetConstructors()[0]] : [];
    }

    #endregion

    #region The class that is being written

    /// <inheritdoc />
    public void ReportError(in LinkageError error, TestJvmClassMethod method) => compilingClass!.ReportError(error);

    /// <inheritdoc />
    public void EmitCallerID(TestCodeGenerator il, bool isLambdaForm) => EmitCall(il, nameof(RuntimeMethods.GetCallerID));

    /// <inheritdoc />
    public void EmitHostCallerID(TestCodeGenerator il) => EmitCall(il, nameof(RuntimeMethods.GetHostCallerID));

    /// <inheritdoc />
    /// <remarks>
    /// The runtime loads the object from a field. Here it is a string, too, so that the listing shows which one it is.
    /// </remarks>
    public void EmitLiveObject(StringConstantHandle constant, TestCodeGenerator il) => il.EmitLdstr((string)classFile.GetConstantPoolConstantLiveObject(constant.Slot));

    /// <inheritdoc />
    public FieldInfo GetMethodTypeField(MethodTypeConstantHandle constant) => compilingClass!.GetField("methodType", constant);

    /// <inheritdoc />
    public FieldInfo GetMethodTypeCacheField(MethodTypeConstantHandle constant) => compilingClass!.GetField("methodTypeCache", constant);

    /// <inheritdoc />
    public FieldInfo GetMethodHandleCacheField(MethodHandleConstantHandle constant) => compilingClass!.GetField("methodHandleCache", constant);

    /// <inheritdoc />
    public FieldInfo DefineDelegateField(Type delegateType) => compilingClass!.DefineField("target", delegateType);

    /// <inheritdoc />
    public MethodBase DefineStub(ReadOnlySpan<TestJavaType> parameterTypes, TestJavaType returnType, bool takesAddress, out TestCodeGenerator il)
    {
        var clrTypes = TypesAsSignatureTypes(parameterTypes);
        if (takesAddress)
            clrTypes[0] = clrTypes[0].MakeByRefType();

        return compilingClass!.DefineStub("stub", TypeAsSignatureType(returnType), clrTypes, out il);
    }

    /// <inheritdoc />
    public CallSiteDefinition<TestCodeGenerator, FieldInfo, MethodBase> DefineCallSite(Type delegateType, TestJavaType returnType) => compilingClass!.DefineCallSite(delegateType, TypeAsSignatureType(returnType));

    /// <inheritdoc />
    public void FinishMethod(TestCodeGenerator il) => compilingClass!.FinishMethod(il);

    /// <inheritdoc />
    public bool EmitLambdaMetafactory(InvokeDynamicConstantHandle constant, TestCodeGenerator il)
    {
        if (!settings.CreatesLambdas)
            return false;

        il.Emit(ILOpCode.Newobj, typeof(Box).GetConstructor([])!);
        return true;
    }

    #endregion

}
