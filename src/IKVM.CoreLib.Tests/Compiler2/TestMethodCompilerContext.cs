using System;
using System.Buffers;
using System.Reflection;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

using ClassFile = ClassFile<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;

/// <summary>
/// The surroundings of the compiler in a test: answers what it asks about a class file with the classes of a <see cref="JavaClassLibrary"/>.
/// </summary>
/// <remarks>
/// In the runtime, the context and what stands for a type or a member are structs, and so they are in the tests that run a part of the compiler alone. Here all
/// of them are classes. The compiler doesn't care.
/// </remarks>
/// <param name="classFile"></param>
/// <param name="jvm">The type system that the class file has been linked with.</param>
/// <param name="settings"></param>
/// <param name="compilingClass">The class that the methods become a part of, or <c>null</c> if the methods are only verified.</param>
sealed partial class TestMethodCompilerContext(ClassFile classFile, TestJvmTypeSystem jvm, TestCompilerSettings settings, TestCompilingClass? compilingClass = null) :
    IMethodCompilerContext<TestCodeGenerator, TestJvmClassMethod, TestJavaType, TestJavaField, TestJavaMethod, Type, FieldInfo, MethodBase>
{

    readonly TestJavaType _currentClass = jvm.LoadType(TestTypes.Object, classFile.Name, LoadMode.Link);

    #region Settings

    /// <inheritdoc />
    public bool EmitsSymbols => settings.EmitsSymbols;

    /// <inheritdoc />
    public bool EmitsStackTraceInfo => settings.EmitsStackTraceInfo;

    /// <inheritdoc />
    public bool BindsDynamically => settings.BindsDynamically;

    /// <inheritdoc />
    public bool ChecksFinalStores => settings.ChecksFinalStores;

    /// <inheritdoc />
    public bool UsesExtendedPrecision => settings.UsesExtendedPrecision;

    /// <inheritdoc />
    public bool IgnoresNopBeforeReturn => settings.IgnoresNopBeforeReturn;

    #endregion

    #region Class

    /// <inheritdoc />
    public string ClassName => classFile.Name;

    /// <inheritdoc />
    public ClassFormatVersion Version => classFile.Version;

    /// <inheritdoc />
    public TestJavaType CurrentClass => _currentClass;

    /// <inheritdoc />
    public TestJavaType HostClass => settings.HostClass ?? _currentClass;

    /// <inheritdoc />
    public bool IsInJavaLangInvoke => _currentClass.Package == TestTypes.MethodHandle.Package;

    #endregion

    #region Method

    /// <inheritdoc />
    public string GetName(TestJvmClassMethod method) => method.Method.Name;

    /// <inheritdoc />
    public string GetDescriptor(TestJvmClassMethod method) => method.Method.Signature;

    /// <inheritdoc />
    public bool IsStatic(TestJvmClassMethod method) => method.Method.IsStatic;

    /// <inheritdoc />
    public bool IsConstructor(TestJvmClassMethod method) => method.Method.IsConstructor;

    /// <inheritdoc />
    public bool IsStaticInitializer(TestJvmClassMethod method) => method.Method.IsClassInitializer;

    /// <inheritdoc />
    public bool IsSynchronized(TestJvmClassMethod method) => method.Method.IsSynchronized;

    /// <inheritdoc />
    public bool IsLambdaForm(TestJvmClassMethod method) => method.Method.IsLambdaFormCompiled;

    /// <inheritdoc />
    public int GetParameterCount(TestJvmClassMethod method) => method.JavaMethod.Parameters.Length;

    /// <inheritdoc />
    public TestJavaType GetParameterType(TestJvmClassMethod method, int index) => method.JavaMethod.Parameters[index];

    /// <inheritdoc />
    public TestJavaType GetReturnType(TestJvmClassMethod method) => method.JavaMethod.ReturnType;

    /// <inheritdoc />
    public ReadOnlySpan<byte> GetCode(TestJvmClassMethod method) => method.Method.CodeBytes;

    /// <inheritdoc />
    public int GetMaxStack(TestJvmClassMethod method) => method.Method.MaxStack;

    /// <inheritdoc />
    public int GetMaxLocals(TestJvmClassMethod method) => method.Method.MaxLocals;

    /// <inheritdoc />
    public ExceptionHandlerTable GetExceptionTable(TestJvmClassMethod method) => method.Method.ExceptionHandlers;

    /// <inheritdoc />
    public ReadOnlySequence<byte>? GetStackMapTable(TestJvmClassMethod method) => method.Method.StackMapTableBytes;

    /// <inheritdoc />
    public LineNumberTable GetLineNumberTable(TestJvmClassMethod method) => method.Method.LineNumberTable;

    /// <inheritdoc />
    public LocalVariableTable GetLocalVariableTable(TestJvmClassMethod method) => method.Method.LocalVariableTable;

    #endregion

    #region Constants

    /// <inheritdoc />
    public ConstantHandle GetConstant(int index) => classFile.Constants.Get(index);

    /// <inheritdoc />
    public bool IsLiveObject(StringConstantHandle constant) => classFile.GetConstantPoolConstantType(constant) == ConstantType.LiveObject;

    /// <inheritdoc />
    public int GetInt32Bits(ConstantHandle constant) => classFile.Constants.GetInt32Bits(constant);

    /// <inheritdoc />
    public long GetInt64Bits(ConstantHandle constant) => classFile.Constants.GetInt64Bits(constant);

    /// <inheritdoc />
    public string GetString(StringConstantHandle constant) => classFile.GetConstantPoolConstantString(constant);

    /// <inheritdoc />
    public string GetUtf8(Utf8ConstantHandle constant) => classFile.GetConstantPoolUtf8String(constant);

    /// <inheritdoc />
    public string GetConstantName(ConstantHandle constant) => classFile.Constants.GetName(constant);

    /// <inheritdoc />
    public string GetConstantDescriptor(ConstantHandle constant) => classFile.Constants.GetDescriptor(constant);

    /// <inheritdoc />
    /// <remarks>
    /// No class file with a dynamic constant gets here, because <see cref="ClassFile"/> refuses it.
    /// </remarks>
    public string GetConstantDescriptor(DynamicConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public string GetConstantClassName(RefConstantHandle constant) => classFile.Constants.GetClassName(constant);

    /// <inheritdoc />
    public TestJavaType GetClass(ClassConstantHandle constant) => classFile.GetConstantPoolClassType(constant);

    /// <inheritdoc />
    public TestJavaType GetClass(RefConstantHandle constant) => classFile.Constants.GetClassType(constant);

    /// <inheritdoc />
    public TestJavaField? GetField(FieldrefConstantHandle constant) => classFile.GetFieldref(constant).GetField();

    /// <inheritdoc />
    public TestJavaType GetFieldType(FieldrefConstantHandle constant) => classFile.GetFieldref(constant).GetFieldType()!;

    /// <inheritdoc />
    /// <remarks>
    /// No class file with a dynamic constant gets here, because <see cref="ClassFile"/> refuses it.
    /// </remarks>
    public TestJavaType GetDynamicConstantType(DynamicConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsDisabledAssertionStatus(FieldrefConstantHandle constant) => classFile.IsDisabledAssertionStatus(classFile.GetFieldref(constant));

    /// <inheritdoc />
    public TestJavaMethod? GetMethod(RefConstantHandle constant) => classFile.GetMethodref(constant).GetMethod();

    /// <inheritdoc />
    public TestJavaMethod? GetSpecialMethod(RefConstantHandle constant) => classFile.GetMethodref(constant).GetMethodForInvokespecial();

    /// <inheritdoc />
    public int GetParameterCount(ConstantHandle constant) => classFile.Constants.GetParameterTypes(constant).Length;

    /// <inheritdoc />
    public TestJavaType GetParameterType(ConstantHandle constant, int index) => classFile.Constants.GetParameterTypes(constant)[index];

    /// <inheritdoc />
    public TestJavaType GetReturnType(ConstantHandle constant) => classFile.Constants.GetReturnType(constant);

    /// <inheritdoc />
    public MethodHandleKind GetMethodHandleKind(MethodHandleConstantHandle constant) => classFile.GetConstantPoolConstantMethodHandle(constant).Kind;

    /// <inheritdoc />
    public RefConstantHandle GetMethodHandleReference(MethodHandleConstantHandle constant) => classFile.GetConstantPoolConstantMethodHandle(constant).Reference;

    /// <inheritdoc />
    public MethodHandleConstantHandle GetBootstrapMethodHandle(InvokeDynamicConstantHandle constant) => GetBootstrapMethod(constant).Method;

    /// <inheritdoc />
    public int GetBootstrapArgumentCount(InvokeDynamicConstantHandle constant) => GetBootstrapMethod(constant).Arguments.Count;

    /// <inheritdoc />
    public ConstantHandle GetBootstrapArgument(InvokeDynamicConstantHandle constant, int index) => GetConstant(GetBootstrapMethod(constant).Arguments[index].Slot);

    /// <summary>
    /// Gets the bootstrap method of a call site.
    /// </summary>
    /// <param name="constant">The constant for the call site.</param>
    /// <returns></returns>
    BootstrapMethod GetBootstrapMethod(InvokeDynamicConstantHandle constant) => classFile.GetBootstrapMethod(classFile.GetInvokeDynamic(constant).BootstrapMethod);

    #endregion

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
    public TestJavaType LoadClass(string name) => FindClass(JavaClassLibrary.Instance.Classes, name) ?? FindClass(TestTypes.Classes, name) ?? new(name, TestTypes.Error);

    /// <summary>
    /// Finds a class that can be loaded by its name.
    /// </summary>
    /// <param name="classes"></param>
    /// <param name="name"></param>
    /// <returns></returns>
    static TestJavaType? FindClass(TestJavaType[] classes, string name) => Array.Find(classes, type => type.Name == name && !type.IsUnloadable);

    #endregion

    #region Types

    /// <inheritdoc />
    public bool IsNil(TestJavaType? type) => type is null;

    /// <inheritdoc />
    public JvmTypeKind GetKind(TestJavaType type) => type.Kind;

    /// <inheritdoc />
    public bool IsSameType(TestJavaType first, TestJavaType second) => first == second;

    /// <inheritdoc />
    public string GetName(TestJavaType type) => type.Name;

    /// <inheritdoc />
    public string GetDescriptor(TestJavaType type) => type.SignatureName;

    /// <inheritdoc />
    public bool IsUnloadable(TestJavaType type) => type.IsUnloadable;

    /// <inheritdoc />
    public bool IsPrimitive(TestJavaType type) => type.IsPrimitive;

    /// <inheritdoc />
    public bool IsInterface(TestJavaType type) => type.IsInterface;

    /// <inheritdoc />
    public bool IsInterfaceOrInterfaceArray(TestJavaType type) => type.InnermostElementType.IsInterface;

    /// <inheritdoc />
    public bool IsAbstract(TestJavaType type) => type.IsInterface || (type.AccessFlags & ClassFileAccessFlags.Abstract) != 0;

    /// <inheritdoc />
    public bool IsFinal(TestJavaType type) => type == TestTypes.String || (type.AccessFlags & ClassFileAccessFlags.Final) != 0;

    /// <inheritdoc />
    public bool IsNonPrimitiveValueType(TestJavaType type) => type.IsValueType;

    /// <inheritdoc />
    public bool IsGhost(TestJavaType type) => type == TestTypes.CharSequence;

    /// <inheritdoc />
    public bool IsGhostArray(TestJavaType type) => type.ArrayRank > 0 && type.InnermostElementType == TestTypes.CharSequence;

    /// <inheritdoc />
    public bool IsRemapped(TestJavaType type) => type == TestTypes.Object || type == TestTypes.String || type == TestTypes.Throwable;

    /// <inheritdoc />
    public bool IsClrType(TestJavaType type) => type == TestTypes.String;

    /// <inheritdoc />
    public bool IsMapUnsafeException(TestJavaType type) => type == TestTypes.Exception || type == TestTypes.RuntimeException;

    #endregion

    #region Classes

    /// <inheritdoc />
    public TestJavaType? GetBaseType(TestJavaType type) => type.BaseType;

    /// <inheritdoc />
    public bool HasUnloadableBaseType(TestJavaType type) => jvm.IsImporter && jvm.HasUnloadableBaseType(type);

    /// <inheritdoc />
    public bool IsSubTypeOf(TestJavaType type, TestJavaType baseType) => jvm.IsSubTypeOf(type, baseType);

    /// <inheritdoc />
    public bool ImplementsInterface(TestJavaType type, TestJavaType interfaceType) => jvm.ImplementsInterface(type, interfaceType);

    /// <inheritdoc />
    public bool NamesInterface(TestJavaType type, TestJavaType interfaceType) => Array.IndexOf(type.Interfaces, interfaceType) >= 0;

    /// <inheritdoc />
    public bool IsAssignableTo(TestJavaType type, TestJavaType target) => jvm.IsAssignableTo(type, target);

    /// <inheritdoc />
    public bool IsAccessibleFrom(TestJavaType type, TestJavaType caller) => (type.InnermostElementType.AccessFlags & ClassFileAccessFlags.Public) != 0 || type.InnermostElementType.Package == caller.Package;

    /// <inheritdoc />
    public TestJavaType GetPublicBaseType(TestJavaType type)
    {
        while ((type.AccessFlags & ClassFileAccessFlags.Public) == 0)
            type = type.BaseType ?? TestTypes.Object;

        return type;
    }

    #endregion

    #region Arrays

    /// <inheritdoc />
    public TestJavaType GetComponentType(TestJavaType arrayType) => jvm.GetElementType(arrayType);

    /// <inheritdoc />
    public TestJavaType MakeArrayType(TestJavaType componentType) => componentType.MakeArrayType();

    /// <inheritdoc />
    public TestJavaType CreateUnloadableType(string name) => jvm.CreateUnloadableType(name);

    #endregion

    #region Fields

    /// <inheritdoc />
    public bool IsNil(TestJavaField? field) => field is null;

    /// <inheritdoc />
    public string GetName(TestJavaField field) => field.Name;

    /// <inheritdoc />
    public TestJavaType GetDeclaringType(TestJavaField field) => field.DeclaringType;

    /// <inheritdoc />
    public TestJavaType GetFieldType(TestJavaField field) => field.FieldType;

    /// <inheritdoc />
    public bool IsStatic(TestJavaField field) => HasFlag(field, ClassFileAccessFlags.Static);

    /// <inheritdoc />
    public bool IsProtected(TestJavaField field) => HasFlag(field, ClassFileAccessFlags.Protected);

    /// <inheritdoc />
    public bool IsFinal(TestJavaField field) => HasFlag(field, ClassFileAccessFlags.Final);

    /// <inheritdoc />
    public bool IsAccessibleFrom(TestJavaField field, TestJavaType referencedType, TestJavaType caller) => IsMemberAccessible(field, referencedType, caller);

    /// <inheritdoc />
    public bool IsProtectedInOtherPackage(TestJavaField field, TestJavaType referencedType) => NeedsOwnObject(field, referencedType);

    /// <summary>
    /// Gets whether the current class can only use a member with its own objects.
    /// </summary>
    /// <param name="member"></param>
    /// <param name="referencedType"></param>
    /// <returns></returns>
    bool NeedsOwnObject(TestJavaMember member, TestJavaType referencedType) =>
        HasFlag(member, ClassFileAccessFlags.Protected) && !HasFlag(member, ClassFileAccessFlags.Static) && member.DeclaringType.Package != _currentClass.Package && !referencedType.IsUnloadable && _currentClass != referencedType && jvm.IsSubTypeOf(_currentClass, referencedType);

    /// <summary>
    /// Gets whether the code of a class can use a member (JVMS 5.4.4).
    /// </summary>
    /// <param name="member"></param>
    /// <param name="referencedType">The class that the constant names.</param>
    /// <param name="caller"></param>
    /// <returns></returns>
    bool IsMemberAccessible(TestJavaMember member, TestJavaType referencedType, TestJavaType caller)
    {
        if (member.DeclaringType == caller)
            return true;

        if (!IsAccessibleFrom(referencedType, caller) || HasFlag(member, ClassFileAccessFlags.Private))
            return false;

        if (HasFlag(member, ClassFileAccessFlags.Public) || member.DeclaringType.Package == caller.Package)
            return true;

        // the constant for a protected member of another package has to name the caller itself, one of its subclasses or one of its superclasses
        return HasFlag(member, ClassFileAccessFlags.Protected) && jvm.IsSubTypeOf(caller, member.DeclaringType) && (HasFlag(member, ClassFileAccessFlags.Static) || referencedType.IsUnloadable || jvm.IsSubTypeOf(referencedType, caller) || jvm.IsSubTypeOf(caller, referencedType));
    }

    /// <summary>
    /// Gets whether a member has an access flag.
    /// </summary>
    /// <param name="member"></param>
    /// <param name="flag"></param>
    /// <returns></returns>
    static bool HasFlag(TestJavaMember member, ClassFileAccessFlags flag) => (member.AccessFlags & flag) != 0;

    #endregion

    #region Methods

    /// <inheritdoc />
    public bool IsNil(TestJavaMethod? method) => method is null;

    /// <inheritdoc />
    public TestJavaMethod? GetMethod(TestJavaType type, string name, string descriptor, bool inherit) => jvm.GetMethod(type, name, descriptor, inherit);

    /// <inheritdoc />
    public TestJavaType? FindDeclaringType(TestJavaType type, string name, string descriptor) => jvm.GetMethod(type, name, descriptor, inherit: true)?.DeclaringType;

    /// <inheritdoc />
    public string GetName(TestJavaMethod method) => method.Name;

    /// <inheritdoc />
    public string GetDescriptor(TestJavaMethod method) => method.Signature;

    /// <inheritdoc />
    public TestJavaType GetDeclaringType(TestJavaMethod method) => method.DeclaringType;

    /// <inheritdoc />
    public int GetParameterCount(TestJavaMethod method) => method.Parameters.Length;

    /// <inheritdoc />
    public TestJavaType GetParameterType(TestJavaMethod method, int index) => method.Parameters[index];

    /// <inheritdoc />
    public TestJavaType GetReturnType(TestJavaMethod method) => method.ReturnType;

    /// <inheritdoc />
    public bool IsStatic(TestJavaMethod method) => HasFlag(method, ClassFileAccessFlags.Static);

    /// <inheritdoc />
    public bool IsPrivate(TestJavaMethod method) => HasFlag(method, ClassFileAccessFlags.Private);

    /// <inheritdoc />
    public bool IsProtected(TestJavaMethod method) => HasFlag(method, ClassFileAccessFlags.Protected);

    /// <inheritdoc />
    public bool IsAbstract(TestJavaMethod method) => HasFlag(method, ClassFileAccessFlags.Abstract);

    /// <inheritdoc />
    public bool IsConstructor(TestJavaMethod method) => method.Name == StringConstants.INIT;

    /// <inheritdoc />
    public bool IsVarArgs(TestJavaMethod method) => HasFlag(method, ClassFileAccessFlags.VarArgs);

    /// <inheritdoc />
    public bool IsFinalizeOrClone(TestJavaMethod method) => method.Name is "finalize" or "clone" && (method.DeclaringType == TestTypes.Object || method.DeclaringType == TestTypes.Throwable);

    /// <inheritdoc />
    public bool IsDynamicOnly(TestJavaMethod method) => method.Name == settings.DynamicOnlyMethod;

    /// <inheritdoc />
    public bool IsAccessibleFrom(TestJavaMethod method, TestJavaType referencedType, TestJavaType caller) => IsMemberAccessible(method, referencedType, caller);

    /// <inheritdoc />
    public bool IsProtectedInOtherPackage(TestJavaMethod method, TestJavaType referencedType) => NeedsOwnObject(method, referencedType);

    /// <inheritdoc />
    public string? FindLoaderConstraintViolation(TestJavaMethod method, RefConstantHandle constant) => settings.LoaderConstraintViolation;

    /// <inheritdoc />
    public bool HasReplacedMethods(TestJvmClassMethod caller) => settings.ReplacedMethods != null;

    /// <inheritdoc />
    public TestJavaMethod? GetReplacement(TestJvmClassMethod caller, RefConstantHandle constant)
    {
        var replaced = classFile.GetMethodref(constant);
        return Array.Find(settings.ReplacedMethods!, method => method.Name == replaced.Name && method.Signature == replaced.Signature && method.DeclaringType == replaced.GetClassType());
    }

    #endregion

}
