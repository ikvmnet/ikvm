using System;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Threading;

using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Which types and methods of .NET stand for those of Java, and the code that works with them. What the runtime would write for a type or a member is
/// as short as possible here, so that the listings show what the compiler does.
/// </summary>
readonly partial struct TestMethodCompilerContext
{

    /// <summary>
    /// The highest number of parameters that a delegate has, as in the runtime.
    /// </summary>
    const int MaxDelegateParameterCount = 8;

    static readonly JavaClassLibrary s_library = JavaClassLibrary.Instance;

    #region .NET types of Java types

    /// <inheritdoc />
    public Type GetClrType(TestJvmType type) => s_library.GetClrType(type.JavaType);

    /// <inheritdoc />
    public Type TypeAsSignatureType(TestJvmType type) => type.JavaType.ElementType is { } elementType ? TypeAsArrayType(new(elementType)).MakeArrayType() : GetClrType(type);

    /// <inheritdoc />
    public Type TypeAsLocalOrStackType(TestJvmType type) => IsGhost(type) || IsNonPrimitiveValueType(type) ? typeof(object) : TypeAsSignatureType(type);

    /// <inheritdoc />
    public Type TypeAsArrayType(TestJvmType type) => IsGhost(type) ? typeof(object) : TypeAsSignatureType(type);

    /// <inheritdoc />
    public Type TypeAsBaseType(TestJvmType type) => GetClrType(type);

    /// <inheritdoc />
    public Type TypeAsExceptionType(TestJvmType type) => GetClrType(type);

    /// <inheritdoc />
    public FieldInfo GetGhostRefField(TestJvmType type) => typeof(CharSequence).GetField(nameof(CharSequence.__ref))!;

    /// <inheritdoc />
    public Type GetDelegateType(ReadOnlySpan<TestJvmType> parameterTypes, TestJvmType returnType)
    {
        var clrTypes = TypesAsSignatureTypes(parameterTypes);
        if (clrTypes.Length > MaxDelegateParameterCount)
            clrTypes = [.. clrTypes.Take(clrTypes.Length - 2), typeof(ArgumentPack<,>).MakeGenericType(clrTypes[clrTypes.Length - 2], clrTypes[clrTypes.Length - 1])];

        return Expression.GetDelegateType([.. clrTypes, TypeAsSignatureType(returnType)]);
    }

    /// <inheritdoc />
    public Type GetMethodTypeDelegate(int constantIndex) => GetDelegateType(GetParameterTypes(constantIndex), GetReturnType(constantIndex));

    /// <summary>
    /// Gets the types of the parameters that a constant names.
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    TestJvmType[] GetParameterTypes(int constantIndex) => classFile.Constants.GetParameterTypes(constantIndex).Select(i => new TestJvmType(i)).ToArray();

    /// <summary>
    /// Gets what <see cref="TypeAsSignatureType"/> gets, for several types.
    /// </summary>
    /// <param name="types"></param>
    /// <returns></returns>
    Type[] TypesAsSignatureTypes(ReadOnlySpan<TestJvmType> types)
    {
        var clrTypes = new Type[types.Length];
        for (var i = 0; i < clrTypes.Length; i++)
            clrTypes[i] = TypeAsSignatureType(types[i]);

        return clrTypes;
    }

    #endregion

    #region Code for Java types

    /// <inheritdoc />
    public void EmitConvStackTypeToSignatureType(TestJvmType type, TestCodeGenerator il)
    {
        if (IsGhost(type))
            il.Emit(ILOpCode.Call, typeof(CharSequence).GetMethod(nameof(CharSequence.Cast))!);
        else if (IsNonPrimitiveValueType(type))
            il.Emit(ILOpCode.Unbox_any, GetClrType(type));
    }

    /// <inheritdoc />
    public void EmitConvSignatureTypeToStackType(TestJvmType type, TestCodeGenerator il)
    {
        if (type.JavaType == TestTypes.PrimitiveByte)
            il.Emit(ILOpCode.Conv_i1);
        else if (IsGhost(type))
            il.Emit(ILOpCode.Call, typeof(CharSequence).GetMethod(nameof(CharSequence.GetObject))!);
        else if (IsNonPrimitiveValueType(type))
            il.Emit(ILOpCode.Box, GetClrType(type));
    }

    /// <inheritdoc />
    public void EmitCheckcast(TestJvmType type, TestCodeGenerator il)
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
    public void EmitAssertType(TestJvmType type, TestCodeGenerator il) => il.Emit(ILOpCode.Call, typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.AssertType))!.MakeGenericMethod(TypeAsLocalOrStackType(type)));

    /// <inheritdoc />
    public void EmitInstanceOf(TestJvmType type, TestCodeGenerator il) => il.Emit(ILOpCode.Call, typeof(CharSequence).GetMethod(nameof(CharSequence.IsInstance))!);

    /// <inheritdoc />
    public void EmitBox(TestJvmType type, TestCodeGenerator il) => il.Emit(ILOpCode.Box, GetClrType(type));

    /// <inheritdoc />
    public void EmitUnbox(TestJvmType type, TestCodeGenerator il) => il.Emit(ILOpCode.Unbox_any, GetClrType(type));

    /// <inheritdoc />
    public void EmitClassLiteral(TestJvmType type, TestCodeGenerator il)
    {
        il.Emit(ILOpCode.Ldtoken, TypeAsSignatureType(type));
        il.Emit(ILOpCode.Call, GetHelperMethod(HelperMethod.GetTypeFromHandle));
    }

    /// <inheritdoc />
    public void EmitDynamicClassLiteral(TestJvmType type, TestCodeGenerator il, bool isLambdaForm)
    {
        il.EmitLdstr(type.JavaType.Name);
        EmitCall(il, nameof(RuntimeMethods.GetDynamicClass));
    }

    /// <inheritdoc />
    public void EmitRunClassConstructor(TestJvmType type, TestCodeGenerator il)
    {
        if (GetClrType(type).TypeInitializer == null)
            return;

        il.Emit(ILOpCode.Ldtoken, GetClrType(type));
        EmitCall(il, nameof(RuntimeMethods.RunClassConstructor));
    }

    /// <inheritdoc />
    public void EmitThrow(TestJvmType type, TestCodeGenerator il, string? message)
    {
        // all errors have the same .NET type here
        il.EmitLdstr(message == null ? type.JavaType.Name : $"{type.JavaType.Name}: {message}");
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
    public FieldAccessKind GetFieldAccessKind(TestJvmField field) => (field.JavaField.AccessFlags & ClassFileAccessFlags.Volatile) == 0 ? FieldAccessKind.Instruction
        : field.JavaField.FieldType == TestTypes.PrimitiveLong ? FieldAccessKind.Method
        : FieldAccessKind.VolatileInstruction;

    /// <inheritdoc />
    public void EmitGet(TestJvmField field, TestCodeGenerator il)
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

        il.Emit(IsStatic(field) ? ILOpCode.Ldsfld : ILOpCode.Ldfld, (FieldInfo)s_library.GetClrMember(field.JavaField));
    }

    /// <inheritdoc />
    public void EmitSet(TestJvmField field, TestCodeGenerator il)
    {
        EmitSetWithoutBarrier(field, il);
        if (GetFieldAccessKind(field) == FieldAccessKind.VolatileInstruction)
            EmitMemoryBarrier(il);
    }

    /// <inheritdoc />
    public void EmitSetWithoutBarrier(TestJvmField field, TestCodeGenerator il)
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

        il.Emit(IsStatic(field) ? ILOpCode.Stsfld : ILOpCode.Stfld, (FieldInfo)s_library.GetClrMember(field.JavaField));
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
    public bool HasCallerID(TestJvmMethod method) => GetClrMethod(method) is { DeclaringType: not TypeBuilder } clrMethod && clrMethod.GetParameters().Any(JavaClassLibrary.IsCallerID);

    /// <inheritdoc />
    public void EmitCall(TestJvmMethod method, TestCodeGenerator il) => il.Emit(ILOpCode.Call, GetClrMethod(method));

    /// <inheritdoc />
    public void EmitCallvirt(TestJvmMethod method, TestCodeGenerator il)
    {
        // a method of a value type can't be virtual, and some instance methods are static ones in .NET
        var clrMethod = GetClrMethod(method);
        il.Emit(clrMethod.IsStatic || clrMethod.DeclaringType!.IsValueType ? ILOpCode.Call : ILOpCode.Callvirt, clrMethod);
    }

    /// <inheritdoc />
    public void EmitNewobj(TestJvmMethod constructor, TestCodeGenerator il) => il.Emit(ILOpCode.Newobj, GetClrMethod(constructor));

    /// <inheritdoc />
    public bool IsIntrinsic(TestJvmMethod method) => GetClrMethod(method).DeclaringType == typeof(Unsafe);

    /// <summary>
    /// Writes the call of another method if the offset is known.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="il"></param>
    /// <param name="caller"></param>
    /// <param name="arguments"></param>
    /// <param name="isExecutedOnce"></param>
    /// <returns></returns>
    public bool EmitIntrinsic(TestJvmMethod method, TestCodeGenerator il, TestJvmClassMethod caller, IntrinsicArgument<TestJvmType>[] arguments, bool isExecutedOnce)
    {
        if (settings.IntrinsicMistake != null)
            throw settings.IntrinsicMistake;

        if (arguments[2].Producer is not { Int64Constant: not null })
            return false;

        EmitCall(il, method.JavaMethod.Name == "getInt" ? isExecutedOnce ? nameof(RuntimeMethods.getIntOnce) : nameof(RuntimeMethods.getIntAtKnownOffset) : nameof(RuntimeMethods.getObjectAtKnownOffset));
        return true;
    }

    /// <summary>
    /// Gets the type of the components of the array that Unsafe.getObject is called with, if the offset is known.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="arguments"></param>
    /// <returns></returns>
    public TestJvmType? GetIntrinsicResultType(TestJvmMethod method, IntrinsicArgument<TestJvmType>[] arguments)
    {
        if (method.JavaMethod.Name != "getObject" || arguments[2].Producer is not { Int64Constant: not null })
            return null;

        return arguments[1].Type is { IsObject: true, Type.JavaType.ElementType: { } componentType } ? new(componentType) : null;
    }

    /// <inheritdoc />
    public TestJvmMethod CreateMethodHandleMethod(int constantIndex, bool isLambdaForm)
    {
        var constant = classFile.GetMethodref(constantIndex);
        var parameterTypes = TypesAsSignatureTypes(GetParameterTypes(constantIndex));
        var clrMethod = compilingClass!.DefineMethod(constant.Name, TypeAsSignatureType(GetReturnType(constantIndex)), constant.Name.StartsWith("linkTo") ? parameterTypes : [typeof(Delegate), .. parameterTypes]);
        return new(s_library.CreateMethod(TestTypes.MethodHandle, constant.Name, constant.Signature, constant.GetArgTypes()!, constant.GetRetType()!, clrMethod));
    }

    /// <summary>
    /// Gets the .NET method that stands for a method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    static MethodBase GetClrMethod(TestJvmMethod method) => (MethodBase)s_library.GetClrMember(method.JavaMethod);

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
    public void EmitLiveObject(int constantIndex, TestCodeGenerator il) => il.EmitLdstr((string)classFile.GetConstantPoolConstantLiveObject((ushort)constantIndex));

    /// <inheritdoc />
    public FieldInfo GetMethodTypeField(int constantIndex) => compilingClass!.GetField("methodType", constantIndex);

    /// <inheritdoc />
    public FieldInfo GetMethodTypeCacheField(int constantIndex) => compilingClass!.GetField("methodTypeCache", constantIndex);

    /// <inheritdoc />
    public FieldInfo GetMethodHandleCacheField(int constantIndex) => compilingClass!.GetField("methodHandleCache", constantIndex);

    /// <inheritdoc />
    public FieldInfo DefineDelegateField(Type delegateType) => compilingClass!.DefineField("target", delegateType);

    /// <inheritdoc />
    public MethodBase DefineStub(ReadOnlySpan<TestJvmType> parameterTypes, TestJvmType returnType, bool takesAddress, out TestCodeGenerator il)
    {
        var clrTypes = TypesAsSignatureTypes(parameterTypes);
        if (takesAddress)
            clrTypes[0] = clrTypes[0].MakeByRefType();

        return compilingClass!.DefineStub("stub", TypeAsSignatureType(returnType), clrTypes, out il);
    }

    /// <inheritdoc />
    public CallSiteDefinition<TestCodeGenerator, FieldInfo, MethodBase> DefineCallSite(Type delegateType, TestJvmType returnType) => compilingClass!.DefineCallSite(delegateType, TypeAsSignatureType(returnType));

    /// <inheritdoc />
    public void FinishMethod(TestCodeGenerator il) => compilingClass!.FinishMethod(il);

    /// <inheritdoc />
    public bool EmitLambdaMetafactory(int constantIndex, TestCodeGenerator il)
    {
        if (!settings.CreatesLambdas)
            return false;

        il.Emit(ILOpCode.Newobj, typeof(Box).GetConstructor([])!);
        return true;
    }

    #endregion

}
