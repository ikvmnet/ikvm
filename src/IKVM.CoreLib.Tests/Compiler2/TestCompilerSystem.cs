using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Threading;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;
using IKVM.CoreLib.Tests.Linking;
using IKVM.CoreLib.Verification;


namespace IKVM.CoreLib.Tests.Compiler2;

using ClassFile = ClassFile<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;
using CodeInfo = CodeInfo<TestJvmTypeSystem, TestJavaType>;
using Method = Method<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;

/// <summary>
/// Answers the compiler's questions with the classes of a <see cref="JavaClassLibrary"/>. What the runtime would write for a type or a member
/// is as short as possible here, so that the listings show what the compiler does.
/// </summary>
/// <param name="jvm"></param>
/// <param name="settings"></param>
readonly struct TestCompilerSystem(TestJvmTypeSystem jvm, TestCompilerSettings settings) :
    IJvmCompilerSystem<TestCompilingClass, TestJvmTypeSystem, TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod, TestCodeGenerator, Type, FieldInfo, MethodBase>,
    IClrCompilerSystem<TestCodeGenerator, Type, MethodBase>
{

    /// <summary>
    /// Gets what the test wants to have different from the defaults.
    /// </summary>
    public TestCompilerSettings Settings => settings;

    static readonly JavaClassLibrary s_library = JavaClassLibrary.Instance;

    #region Well-known types

    /// <inheritdoc />
    public TestJavaType TypeOfJavaLangObject => TestTypes.Object;

    /// <inheritdoc />
    public TestJavaType TypeOfJavaLangThrowable => TestTypes.Throwable;

    /// <inheritdoc />
    public TestJavaType TypeOfJavaLangString => TestTypes.String;

    /// <inheritdoc />
    public TestJavaType TypeOfJavaLangClass => TestTypes.Class;

    /// <inheritdoc />
    public TestJavaType TypeOfJavaLangInvokeMethodHandle => TestTypes.MethodHandle;

    /// <inheritdoc />
    public TestJavaType TypeOfJavaLangInvokeMethodType => TestTypes.MethodType;

    /// <inheritdoc />
    public TestJavaType TypeOfCliSystemObject => TestTypes.Missing;

    /// <inheritdoc />
    public TestJavaType TypeOfCliSystemException => TestTypes.Missing;

    /// <inheritdoc />
    public TestJavaType TypeOfVoid => TestTypes.PrimitiveVoid;

    /// <inheritdoc />
    public TestJavaType TypeOfBoolean => TestTypes.PrimitiveBoolean;

    /// <inheritdoc />
    public TestJavaType TypeOfByte => TestTypes.PrimitiveByte;

    /// <inheritdoc />
    public TestJavaType TypeOfChar => TestTypes.PrimitiveChar;

    /// <inheritdoc />
    public TestJavaType TypeOfShort => TestTypes.PrimitiveShort;

    /// <inheritdoc />
    public TestJavaType TypeOfInt => TestTypes.PrimitiveInt;

    /// <inheritdoc />
    public TestJavaType TypeOfLong => TestTypes.PrimitiveLong;

    /// <inheritdoc />
    public TestJavaType TypeOfFloat => TestTypes.PrimitiveFloat;

    /// <inheritdoc />
    public TestJavaType TypeOfDouble => TestTypes.PrimitiveDouble;

    /// <inheritdoc />
    public TestJavaType TypeOfVerifierNull => TestTypes.VerifierNull;

    /// <inheritdoc />
    public TestJavaType LoadClassCritical(string name) => s_library.Classes.FirstOrDefault(i => i.Name == name) ?? TestTypes.Classes.FirstOrDefault(i => i.Name == name && !i.IsUnloadable) ?? new(name, TestTypes.Error);

    #endregion

    #region Types

    /// <inheritdoc />
    public bool IsNil(TestJavaType? type) => type == null;

    /// <inheritdoc />
    public bool IsSameType(TestJavaType? type, TestJavaType? other) => type == other;

    /// <inheritdoc />
    public string GetSignatureName(TestJavaType type) => jvm.GetSignatureName(type);

    /// <inheritdoc />
    public bool IsUnloadable(TestJavaType type) => jvm.IsUnloadable(type);

    /// <inheritdoc />
    public bool IsPrimitive(TestJavaType type) => jvm.IsPrimitive(type);

    /// <inheritdoc />
    public bool IsNonPrimitiveValueType(TestJavaType type) => jvm.IsNonPrimitiveValueType(type);

    /// <inheritdoc />
    public bool IsInterface(TestJavaType type) => jvm.IsInterface(type);

    /// <inheritdoc />
    public bool IsInterfaceOrInterfaceArray(TestJavaType type) => jvm.IsInterfaceOrInterfaceArray(type);

    /// <inheritdoc />
    public bool IsGhost(TestJavaType type) => type == TestTypes.CharSequence;

    /// <inheritdoc />
    public bool IsGhostArray(TestJavaType type) => IsArray(type) && IsGhost(type.InnermostElementType);

    /// <inheritdoc />
    public bool IsArray(TestJavaType type) => type.ArrayRank > 0;

    /// <inheritdoc />
    public int GetArrayRank(TestJavaType type) => jvm.GetArrayRank(type);

    /// <inheritdoc />
    public TestJavaType GetElementType(TestJavaType type) => jvm.GetElementType(type);

    /// <inheritdoc />
    public bool IsFinal(TestJavaType type) => type == TestTypes.String || (type.AccessFlags & ClassFileAccessFlags.Final) != 0;

    /// <inheritdoc />
    public bool IsRemapped(TestJavaType type) => type == TestTypes.Object || type == TestTypes.String || type == TestTypes.Throwable;

    /// <inheritdoc />
    public bool IsClrType(TestJavaType type) => type == TestTypes.String;

    /// <inheritdoc />
    public bool IsMapUnsafeException(TestJavaType type) => type == TestTypes.Exception || type == TestTypes.RuntimeException;

    /// <inheritdoc />
    public bool IsSubTypeOf(TestJavaType type, TestJavaType baseType) => jvm.IsSubTypeOf(type, baseType);

    /// <inheritdoc />
    public bool IsAssignableTo(TestJavaType type, TestJavaType target) => jvm.IsAssignableTo(type, target);

    /// <inheritdoc />
    public bool IsAccessibleFrom(TestJavaType type, TestJavaType other) => jvm.IsAccessibleFrom(type, other);

    /// <inheritdoc />
    public bool IsPackageAccessibleFrom(TestJavaType type, TestJavaType other) => type.Package == other.Package;

    /// <inheritdoc />
    public TestJavaType GetPublicBaseType(TestJavaType type) => jvm.GetPublicBaseType(type);

    /// <inheritdoc />
    public TestJavaMethod? GetMethod(TestJavaType type, string name, string signature, bool inherit) => jvm.GetMethod(type, name, signature, inherit);

    #endregion

    #region The .NET types of Java types

    /// <inheritdoc />
    public Type GetClrType(TestJavaType type) => s_library.GetClrType(type);

    /// <inheritdoc />
    public Type TypeAsSignatureType(TestJavaType type) => IsArray(type) ? TypeAsArrayType(type.ElementType!).MakeArrayType() : GetClrType(type);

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
    public Type CreateMethodHandleDelegateType(TestJavaType[] args, TestJavaType returnType)
    {
        var system = this;
        return Expression.GetDelegateType([.. args.Select(i => system.TypeAsSignatureType(i)), TypeAsSignatureType(returnType)]);
    }

    /// <inheritdoc />
    public Type CreateDelegateTypeForLoadConstant(TestJavaType[] args, TestJavaType returnType) => CreateMethodHandleDelegateType(args, returnType);

    #endregion

    #region Code for Java types

    /// <inheritdoc />
    public void EmitConvStackTypeToSignatureType(TestJavaType type, TestCodeGenerator il, TestJavaType? stackType)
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
            EmitConvStackTypeToSignatureType(type, il, null);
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
    public void EmitRunClassConstructor(TestJavaType type, TestCodeGenerator il)
    {
        if (GetClrType(type).TypeInitializer == null)
            return;

        il.Emit(ILOpCode.Ldtoken, GetClrType(type));
        il.Emit(ILOpCode.Call, typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.RunClassConstructor))!);
    }

    /// <inheritdoc />
    public void EmitThrow(TestJavaType type, TestCodeGenerator il, string? message = null)
    {
        // all errors have the same .NET type here
        il.EmitLdstr(message == null ? type.Name : $"{type.Name}: {message}");
        il.Emit(ILOpCode.Newobj, typeof(JavaError).GetConstructor([typeof(string)])!);
        il.Emit(ILOpCode.Throw);
    }

    #endregion

    #region Members

    /// <inheritdoc />
    public string GetName(TestJavaMember member) => member.Name;

    /// <inheritdoc />
    public string GetSignature(TestJavaMember member) => member.Signature;

    /// <inheritdoc />
    public TestJavaType GetDeclaringType(TestJavaMember member) => member.DeclaringType;

    /// <inheritdoc />
    public bool IsStatic(TestJavaMember member) => (member.AccessFlags & ClassFileAccessFlags.Static) != 0;

    /// <inheritdoc />
    public bool IsPrivate(TestJavaMember member) => (member.AccessFlags & ClassFileAccessFlags.Private) != 0;

    /// <inheritdoc />
    public bool IsProtected(TestJavaMember member) => (member.AccessFlags & ClassFileAccessFlags.Protected) != 0;

    /// <inheritdoc />
    public bool IsFinal(TestJavaMember member) => (member.AccessFlags & ClassFileAccessFlags.Final) != 0;

    #endregion

    #region Fields

    /// <inheritdoc />
    public TestJavaType GetFieldType(TestJavaField field) => field.FieldType;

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
                il.Emit(ILOpCode.Call, typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.getVolatileLong))!);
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
                il.Emit(ILOpCode.Call, typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.setVolatileLong))!);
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
    public TestJavaType[] GetParameters(TestJavaMethod method) => method.Parameters;

    /// <inheritdoc />
    public TestJavaType GetReturnType(TestJavaMethod method) => method.ReturnType;

    /// <inheritdoc />
    public bool IsConstructor(TestJavaMethod method) => method.Name == "<init>";

    /// <inheritdoc />
    public bool IsAbstract(TestJavaMethod method) => (method.AccessFlags & ClassFileAccessFlags.Abstract) != 0;

    /// <inheritdoc />
    public bool IsFinalizeOrClone(TestJavaMethod method) => false;

    /// <inheritdoc />
    public bool IsVarArgs(TestJavaMethod method) => (method.AccessFlags & ClassFileAccessFlags.VarArgs) != 0;

    /// <inheritdoc />
    public bool IsDynamicOnly(TestJavaMethod method) => false;

    /// <inheritdoc />
    /// <remarks>
    /// A method of the class that is being compiled is a stub, which has none.
    /// </remarks>
    public bool HasCallerID(TestJavaMethod method) => (MethodBase)s_library.GetClrMember(method) is { DeclaringType: not TypeBuilder } clrMethod && clrMethod.GetParameters().Any(JavaClassLibrary.IsCallerID);

    /// <inheritdoc />
    public bool IsIntrinsic(TestJavaMethod method) => s_library.GetClrMember(method).DeclaringType == typeof(Unsafe);

    /// <inheritdoc />
    public string? FindLoaderConstraintViolation(TestJavaMethod method, TestJavaType referencedType, TestJavaType caller, TestJavaType[] argTypes, TestJavaType returnType) => settings.LoaderConstraintViolation;

    /// <inheritdoc />
    public void EnsureLinked(TestJavaMethod method, LoadMode mode) => jvm.EnsureLinked(method, mode);

    /// <inheritdoc />
    public TestJavaMethod[]? GetReplacedMethods(TestJavaMethod method) => settings.ReplacedMethods;

    /// <inheritdoc />
    public CodeInfo AnalyzeMethod(TestJavaType? host, TestJavaType type, TestJavaMethod method, ClassFile classFile, Method m, out UntangledExceptionTable exceptions, out List<string>? hardErrors) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool EmitIntrinsic(TestJavaMethod method, TestCompilingClass compilingClass, TestCodeGenerator il, CodeInfo codeInfo, int opcodeIndex, TestJavaMethod caller, ClassFile classFile, PassInstructions code, InstructionFlags[] flags) => throw new NotSupportedException();

    /// <summary>
    /// Writes the call of another method if the offset is known.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="compilingClass"></param>
    /// <param name="il"></param>
    /// <param name="caller"></param>
    /// <param name="classFile"></param>
    /// <param name="arguments"></param>
    /// <param name="isExecutedOnce"></param>
    /// <returns></returns>
    public bool EmitIntrinsic(TestJavaMethod method, TestCompilingClass compilingClass, TestCodeGenerator il, TestJavaMethod caller, ClassFile classFile, IntrinsicArgument<TestJavaType>[] arguments, bool isExecutedOnce)
    {
        if (arguments[2].Producer is not { Int64Constant: not null })
            return false;

        var name = method.Name == "getInt" ? isExecutedOnce ? nameof(RuntimeMethods.getIntOnce) : nameof(RuntimeMethods.getIntAtKnownOffset) : nameof(RuntimeMethods.getObjectAtKnownOffset);
        il.Emit(ILOpCode.Call, typeof(RuntimeMethods).GetMethod(name)!);
        return true;
    }

    /// <summary>
    /// Gets the type of the components of the array that Unsafe.getObject is called with, if the offset is known.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="arguments"></param>
    /// <returns></returns>
    public TestJavaType? GetIntrinsicResultType(TestJavaMethod method, IntrinsicArgument<TestJavaType>[] arguments) => method.Name == "getObject" && arguments[2].Producer is { Int64Constant: not null } ? arguments[1].Type.Type?.ElementType : null;

    /// <inheritdoc />
    public void EmitCall(TestJavaMethod method, TestCodeGenerator il) => il.Emit(ILOpCode.Call, (MethodBase)s_library.GetClrMember(method));

    /// <inheritdoc />
    public void EmitCallvirt(TestJavaMethod method, TestCodeGenerator il)
    {
        // a method of a value type can't be virtual, and some instance methods are static ones in .NET
        var clrMethod = (MethodBase)s_library.GetClrMember(method);
        il.Emit(clrMethod.IsStatic || clrMethod.DeclaringType!.IsValueType ? ILOpCode.Call : ILOpCode.Callvirt, clrMethod);
    }

    /// <inheritdoc />
    public void EmitNewobj(TestJavaMethod method, TestCodeGenerator il) => il.Emit(ILOpCode.Newobj, (MethodBase)s_library.GetClrMember(method));

    /// <inheritdoc />
    public TestJavaMethod CreateMethodHandleMethod(TestCompilingClass compilingClass, string name, string signature, TestJavaType returnType, TestJavaType[] args, bool lambdaFormCompiled) => s_library.CreateMethod(TestTypes.MethodHandle, name, signature, args, returnType, compilingClass.DefineMethod(name, TypeAsSignatureType(returnType), name.StartsWith("linkTo") ? [.. args.Select(TypeAsSignatureType)] : [typeof(Delegate), .. args.Select(TypeAsSignatureType)]));

    /// <inheritdoc />
    public TestJavaMethod CreateStubMethod(TestJavaType declaringType, string name, string signature, TestJavaType returnType, TestJavaType[] args, bool isStatic, MethodBase stub) => throw new NotSupportedException();

    #endregion

    #region .NET

    /// <inheritdoc />
    public bool UsesExtendedPrecision => settings.UsesExtendedPrecision;

    /// <inheritdoc />
    public bool IgnoresNopBeforeReturn => settings.IgnoresNopBeforeReturn;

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
    public Type MakeJaggedArrayType(Type elementType, int dimensions) => dimensions == 0 ? elementType : MakeJaggedArrayType(elementType, dimensions - 1).MakeArrayType();

    /// <inheritdoc />
    public MethodBase GetDelegateInvokeMethod(Type delegateType) => delegateType.GetMethod("Invoke")!;

    /// <inheritdoc />
    public IReadOnlyList<MethodBase> GetArgumentPackConstructors(Type delegateType) => [];

    /// <inheritdoc />
    public void EmitCallDelegateInvokeMethod(Type delegateType, TestCodeGenerator il) => throw new NotSupportedException();

    #endregion

}
