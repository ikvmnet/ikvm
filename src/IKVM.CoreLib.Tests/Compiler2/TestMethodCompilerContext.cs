using System;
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
/// <param name="classFile"></param>
/// <param name="jvm">The type system that the class file has been linked with.</param>
/// <param name="settings"></param>
/// <param name="compilingClass">The class that the methods become a part of, or <c>null</c> if the methods are only verified.</param>
readonly partial struct TestMethodCompilerContext(ClassFile classFile, TestJvmTypeSystem jvm, TestCompilerSettings settings, TestCompilingClass? compilingClass = null) :
    IMethodCompilerContext<TestCodeGenerator, TestJvmClassMethod, TestJvmType, TestJvmField, TestJvmMethod, Type, FieldInfo, MethodBase>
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
    public TestJvmType CurrentClass => new(_currentClass);

    /// <inheritdoc />
    public TestJvmType HostClass => new(settings.HostClass ?? _currentClass);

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
    public TestJvmType GetParameterType(TestJvmClassMethod method, int index) => new(method.JavaMethod.Parameters[index]);

    /// <inheritdoc />
    public TestJvmType GetReturnType(TestJvmClassMethod method) => new(method.JavaMethod.ReturnType);

    /// <inheritdoc />
    public ReadOnlySpan<byte> GetCode(TestJvmClassMethod method) => method.Method.CodeBytes;

    /// <inheritdoc />
    public int GetMaxStack(TestJvmClassMethod method) => method.Method.MaxStack;

    /// <inheritdoc />
    public int GetMaxLocals(TestJvmClassMethod method) => method.Method.MaxLocals;

    /// <inheritdoc />
    public ExceptionHandlerTable GetExceptionTable(TestJvmClassMethod method) => method.Method.ExceptionHandlers;

    /// <inheritdoc />
    public ReadOnlyMemory<byte>? GetStackMapTable(TestJvmClassMethod method) => method.Method.StackMapTableBytes;

    /// <inheritdoc />
    public LineNumberTable GetLineNumberTable(TestJvmClassMethod method) => method.Method.LineNumberTable;

    /// <inheritdoc />
    public LocalVariableTable GetLocalVariableTable(TestJvmClassMethod method) => method.Method.LocalVariableTable;

    #endregion

    #region Constants

    /// <inheritdoc />
    public ConstantKind GetConstantKind(int constantIndex) => classFile.Constants.GetKind(constantIndex);

    /// <inheritdoc />
    public bool IsLiveObject(int constantIndex) => classFile.GetConstantPoolConstantType(constantIndex) == ConstantType.LiveObject;

    /// <inheritdoc />
    public int GetInt32Bits(int constantIndex) => classFile.Constants.GetInt32Bits(constantIndex);

    /// <inheritdoc />
    public long GetInt64Bits(int constantIndex) => classFile.Constants.GetInt64Bits(constantIndex);

    /// <inheritdoc />
    public string GetString(int constantIndex) => classFile.GetConstantPoolConstantString(constantIndex);

    /// <inheritdoc />
    public string GetUtf8(int constantIndex) => classFile.GetConstantPoolUtf8String(new((ushort)constantIndex));

    /// <inheritdoc />
    public string GetConstantName(int constantIndex) => classFile.Constants.GetName(constantIndex);

    /// <inheritdoc />
    public string GetConstantDescriptor(int constantIndex) => classFile.Constants.GetDescriptor(constantIndex);

    /// <inheritdoc />
    public string GetConstantClassName(int constantIndex) => classFile.Constants.GetClassName(constantIndex);

    /// <inheritdoc />
    public TestJvmType GetClass(int constantIndex) => new(classFile.Constants.GetClassType(constantIndex));

    /// <inheritdoc />
    public TestJvmField? GetField(int constantIndex) => classFile.GetFieldref((ushort)constantIndex).GetField() is { } field ? new(field) : null;

    /// <inheritdoc />
    public TestJvmType GetFieldType(int constantIndex) => new(classFile.GetFieldref((ushort)constantIndex).GetFieldType()!);

    /// <inheritdoc />
    public bool IsDisabledAssertionStatus(int constantIndex) => classFile.IsDisabledAssertionStatus(classFile.GetFieldref((ushort)constantIndex));

    /// <inheritdoc />
    public TestJvmMethod? GetMethod(int constantIndex) => classFile.GetMethodref(constantIndex).GetMethod() is { } method ? new(method) : null;

    /// <inheritdoc />
    public TestJvmMethod? GetSpecialMethod(int constantIndex) => classFile.GetMethodref(constantIndex).GetMethodForInvokespecial() is { } method ? new(method) : null;

    /// <inheritdoc />
    public int GetParameterCount(int constantIndex) => classFile.Constants.GetParameterTypes(constantIndex).Length;

    /// <inheritdoc />
    public TestJvmType GetParameterType(int constantIndex, int index) => new(classFile.Constants.GetParameterTypes(constantIndex)[index]);

    /// <inheritdoc />
    public TestJvmType GetReturnType(int constantIndex) => new(classFile.Constants.GetReturnType(constantIndex));

    /// <inheritdoc />
    public MethodHandleKind GetMethodHandleKind(int constantIndex) => classFile.GetConstantPoolConstantMethodHandle((ushort)constantIndex).Kind;

    /// <inheritdoc />
    public int GetMethodHandleReference(int constantIndex) => classFile.GetConstantPoolConstantMethodHandle((ushort)constantIndex).Reference.Slot;

    /// <inheritdoc />
    public int GetBootstrapMethodHandle(int constantIndex) => GetBootstrapMethod(constantIndex).Method.Slot;

    /// <inheritdoc />
    public int GetBootstrapArgumentCount(int constantIndex) => GetBootstrapMethod(constantIndex).Arguments.Count;

    /// <inheritdoc />
    public int GetBootstrapArgument(int constantIndex, int index) => GetBootstrapMethod(constantIndex).Arguments[index].Slot;

    /// <summary>
    /// Gets the bootstrap method of a call site.
    /// </summary>
    /// <param name="constantIndex">The constant for the call site.</param>
    /// <returns></returns>
    BootstrapMethod GetBootstrapMethod(int constantIndex) => classFile.GetBootstrapMethod(classFile.GetInvokeDynamic(new((ushort)constantIndex)).BootstrapMethod);

    #endregion

    #region Well-known types

    /// <inheritdoc />
    public TestJvmType TypeOfJavaLangObject => new(TestTypes.Object);

    /// <inheritdoc />
    public TestJvmType TypeOfJavaLangThrowable => new(TestTypes.Throwable);

    /// <inheritdoc />
    public TestJvmType TypeOfJavaLangString => new(TestTypes.String);

    /// <inheritdoc />
    public TestJvmType TypeOfJavaLangClass => new(TestTypes.Class);

    /// <inheritdoc />
    public TestJvmType TypeOfJavaLangInvokeMethodHandle => new(TestTypes.MethodHandle);

    /// <inheritdoc />
    public TestJvmType TypeOfJavaLangInvokeMethodType => new(TestTypes.MethodType);

    /// <inheritdoc />
    public TestJvmType TypeOfCliSystemObject => new(TestTypes.Missing);

    /// <inheritdoc />
    public TestJvmType TypeOfCliSystemException => new(TestTypes.Missing);

    /// <inheritdoc />
    public TestJvmType TypeOfVoid => new(TestTypes.PrimitiveVoid);

    /// <inheritdoc />
    public TestJvmType TypeOfBoolean => new(TestTypes.PrimitiveBoolean);

    /// <inheritdoc />
    public TestJvmType TypeOfByte => new(TestTypes.PrimitiveByte);

    /// <inheritdoc />
    public TestJvmType TypeOfChar => new(TestTypes.PrimitiveChar);

    /// <inheritdoc />
    public TestJvmType TypeOfShort => new(TestTypes.PrimitiveShort);

    /// <inheritdoc />
    public TestJvmType TypeOfInt => new(TestTypes.PrimitiveInt);

    /// <inheritdoc />
    public TestJvmType TypeOfLong => new(TestTypes.PrimitiveLong);

    /// <inheritdoc />
    public TestJvmType TypeOfFloat => new(TestTypes.PrimitiveFloat);

    /// <inheritdoc />
    public TestJvmType TypeOfDouble => new(TestTypes.PrimitiveDouble);

    /// <inheritdoc />
    public TestJvmType LoadClass(string name) => new(FindClass(JavaClassLibrary.Instance.Classes, name) ?? FindClass(TestTypes.Classes, name) ?? new(name, TestTypes.Error));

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
    public JvmTypeKind GetKind(TestJvmType type) => type.JavaType.Kind;

    /// <inheritdoc />
    public bool IsSameType(TestJvmType first, TestJvmType second) => first.JavaType == second.JavaType;

    /// <inheritdoc />
    public string GetName(TestJvmType type) => type.JavaType.Name;

    /// <inheritdoc />
    public string GetDescriptor(TestJvmType type) => type.JavaType.SignatureName;

    /// <inheritdoc />
    public bool IsUnloadable(TestJvmType type) => type.JavaType.IsUnloadable;

    /// <inheritdoc />
    public bool IsPrimitive(TestJvmType type) => type.JavaType.IsPrimitive;

    /// <inheritdoc />
    public bool IsInterface(TestJvmType type) => type.JavaType.IsInterface;

    /// <inheritdoc />
    public bool IsInterfaceOrInterfaceArray(TestJvmType type) => type.JavaType.InnermostElementType.IsInterface;

    /// <inheritdoc />
    public bool IsAbstract(TestJvmType type) => type.JavaType.IsInterface || (type.JavaType.AccessFlags & ClassFileAccessFlags.Abstract) != 0;

    /// <inheritdoc />
    public bool IsFinal(TestJvmType type) => type.JavaType == TestTypes.String || (type.JavaType.AccessFlags & ClassFileAccessFlags.Final) != 0;

    /// <inheritdoc />
    public bool IsNonPrimitiveValueType(TestJvmType type) => type.JavaType.IsValueType;

    /// <inheritdoc />
    public bool IsGhost(TestJvmType type) => type.JavaType == TestTypes.CharSequence;

    /// <inheritdoc />
    public bool IsGhostArray(TestJvmType type) => type.JavaType.ArrayRank > 0 && type.JavaType.InnermostElementType == TestTypes.CharSequence;

    /// <inheritdoc />
    public bool IsRemapped(TestJvmType type) => type.JavaType == TestTypes.Object || type.JavaType == TestTypes.String || type.JavaType == TestTypes.Throwable;

    /// <inheritdoc />
    public bool IsClrType(TestJvmType type) => type.JavaType == TestTypes.String;

    /// <inheritdoc />
    public bool IsMapUnsafeException(TestJvmType type) => type.JavaType == TestTypes.Exception || type.JavaType == TestTypes.RuntimeException;

    #endregion

    #region Classes

    /// <inheritdoc />
    public TestJvmType? GetBaseType(TestJvmType type) => type.JavaType.BaseType is { } baseType ? new(baseType) : null;

    /// <inheritdoc />
    public bool HasUnloadableBaseType(TestJvmType type) => jvm.IsImporter && jvm.HasUnloadableBaseType(type.JavaType);

    /// <inheritdoc />
    public bool IsSubTypeOf(TestJvmType type, TestJvmType baseType) => jvm.IsSubTypeOf(type.JavaType, baseType.JavaType);

    /// <inheritdoc />
    public bool ImplementsInterface(TestJvmType type, TestJvmType interfaceType) => jvm.ImplementsInterface(type.JavaType, interfaceType.JavaType);

    /// <inheritdoc />
    public bool NamesInterface(TestJvmType type, TestJvmType interfaceType) => Array.IndexOf(type.JavaType.Interfaces, interfaceType.JavaType) >= 0;

    /// <inheritdoc />
    public bool IsAssignableTo(TestJvmType type, TestJvmType target) => jvm.IsAssignableTo(type.JavaType, target.JavaType);

    /// <inheritdoc />
    public bool IsAccessibleFrom(TestJvmType type, TestJvmType caller) => IsAccessibleFrom(type.JavaType, caller.JavaType);

    /// <inheritdoc />
    public TestJvmType GetPublicBaseType(TestJvmType type)
    {
        while ((type.JavaType.AccessFlags & ClassFileAccessFlags.Public) == 0)
            type = new(type.JavaType.BaseType ?? TestTypes.Object);

        return type;
    }

    /// <summary>
    /// Gets whether the code of a class can use a type.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="caller"></param>
    /// <returns></returns>
    static bool IsAccessibleFrom(TestJavaType type, TestJavaType caller) => (type.InnermostElementType.AccessFlags & ClassFileAccessFlags.Public) != 0 || type.InnermostElementType.Package == caller.Package;

    #endregion

    #region Arrays

    /// <inheritdoc />
    public TestJvmType GetComponentType(TestJvmType arrayType) => new(jvm.GetElementType(arrayType.JavaType));

    /// <inheritdoc />
    public TestJvmType MakeArrayType(TestJvmType componentType) => new(componentType.JavaType.MakeArrayType());

    /// <inheritdoc />
    public TestJvmType CreateUnloadableType(string name) => new(jvm.CreateUnloadableType(name));

    #endregion

    #region Fields

    /// <inheritdoc />
    public string GetName(TestJvmField field) => field.JavaField.Name;

    /// <inheritdoc />
    public TestJvmType GetDeclaringType(TestJvmField field) => new(field.JavaField.DeclaringType);

    /// <inheritdoc />
    public TestJvmType GetFieldType(TestJvmField field) => new(field.JavaField.FieldType);

    /// <inheritdoc />
    public bool IsStatic(TestJvmField field) => IsStatic(field.JavaField);

    /// <inheritdoc />
    public bool IsProtected(TestJvmField field) => IsProtected(field.JavaField);

    /// <inheritdoc />
    public bool IsFinal(TestJvmField field) => (field.JavaField.AccessFlags & ClassFileAccessFlags.Final) != 0;

    /// <inheritdoc />
    public bool IsAccessibleFrom(TestJvmField field, TestJvmType referencedType, TestJvmType caller) => IsAccessibleFrom(field.JavaField, referencedType.JavaType, caller.JavaType);

    /// <inheritdoc />
    public bool IsProtectedInOtherPackage(TestJvmField field, TestJvmType referencedType) => IsProtectedInOtherPackage(field.JavaField, referencedType.JavaType);

    /// <summary>
    /// Gets whether the current class can only use a member with its own objects.
    /// </summary>
    /// <param name="member"></param>
    /// <param name="referencedType"></param>
    /// <returns></returns>
    bool IsProtectedInOtherPackage(TestJavaMember member, TestJavaType referencedType) =>
        IsProtected(member) && !IsStatic(member) && member.DeclaringType.Package != _currentClass.Package && !referencedType.IsUnloadable && _currentClass != referencedType && jvm.IsSubTypeOf(_currentClass, referencedType);

    /// <summary>
    /// Gets whether the code of a class can use a member, whatever object it belongs to (JVMS 5.4.4).
    /// </summary>
    /// <param name="member"></param>
    /// <param name="referencedType">The class that the constant names.</param>
    /// <param name="caller"></param>
    /// <returns></returns>
    bool IsAccessibleFrom(TestJavaMember member, TestJavaType referencedType, TestJavaType caller)
    {
        if (member.DeclaringType == caller)
            return true;

        if (!IsAccessibleFrom(referencedType, caller) || (member.AccessFlags & ClassFileAccessFlags.Private) != 0)
            return false;

        if ((member.AccessFlags & ClassFileAccessFlags.Public) != 0 || member.DeclaringType.Package == caller.Package)
            return true;

        // with a protected member of another package the object has to be one of the caller's own
        return IsProtected(member) && jvm.IsSubTypeOf(caller, member.DeclaringType) && (IsStatic(member) || referencedType.IsUnloadable || jvm.IsSubTypeOf(referencedType, caller));
    }

    /// <summary>
    /// Gets whether a member is static.
    /// </summary>
    /// <param name="member"></param>
    /// <returns></returns>
    static bool IsStatic(TestJavaMember member) => (member.AccessFlags & ClassFileAccessFlags.Static) != 0;

    /// <summary>
    /// Gets whether a member is protected.
    /// </summary>
    /// <param name="member"></param>
    /// <returns></returns>
    static bool IsProtected(TestJavaMember member) => (member.AccessFlags & ClassFileAccessFlags.Protected) != 0;

    #endregion

    #region Methods

    /// <inheritdoc />
    public TestJvmMethod? GetMethod(TestJvmType type, string name, string descriptor, bool inherit) => jvm.GetMethod(type.JavaType, name, descriptor, inherit) is { } method ? new(method) : null;

    /// <inheritdoc />
    public TestJvmType? FindDeclaringType(TestJvmType type, string name, string descriptor) => jvm.GetMethod(type.JavaType, name, descriptor, inherit: true) is { } method ? new(method.DeclaringType) : null;

    /// <inheritdoc />
    public string GetName(TestJvmMethod method) => method.JavaMethod.Name;

    /// <inheritdoc />
    public string GetDescriptor(TestJvmMethod method) => method.JavaMethod.Signature;

    /// <inheritdoc />
    public TestJvmType GetDeclaringType(TestJvmMethod method) => new(method.JavaMethod.DeclaringType);

    /// <inheritdoc />
    public int GetParameterCount(TestJvmMethod method) => method.JavaMethod.Parameters.Length;

    /// <inheritdoc />
    public TestJvmType GetParameterType(TestJvmMethod method, int index) => new(method.JavaMethod.Parameters[index]);

    /// <inheritdoc />
    public TestJvmType GetReturnType(TestJvmMethod method) => new(method.JavaMethod.ReturnType);

    /// <inheritdoc />
    public bool IsStatic(TestJvmMethod method) => IsStatic(method.JavaMethod);

    /// <inheritdoc />
    public bool IsPrivate(TestJvmMethod method) => (method.JavaMethod.AccessFlags & ClassFileAccessFlags.Private) != 0;

    /// <inheritdoc />
    public bool IsProtected(TestJvmMethod method) => IsProtected(method.JavaMethod);

    /// <inheritdoc />
    public bool IsAbstract(TestJvmMethod method) => (method.JavaMethod.AccessFlags & ClassFileAccessFlags.Abstract) != 0;

    /// <inheritdoc />
    public bool IsConstructor(TestJvmMethod method) => method.JavaMethod.Name == StringConstants.INIT;

    /// <inheritdoc />
    public bool IsVarArgs(TestJvmMethod method) => (method.JavaMethod.AccessFlags & ClassFileAccessFlags.VarArgs) != 0;

    /// <inheritdoc />
    public bool IsFinalizeOrClone(TestJvmMethod method) => method.JavaMethod.Name is "finalize" or "clone" && (method.JavaMethod.DeclaringType == TestTypes.Object || method.JavaMethod.DeclaringType == TestTypes.Throwable);

    /// <inheritdoc />
    public bool IsDynamicOnly(TestJvmMethod method) => method.JavaMethod.Name == settings.DynamicOnlyMethod;

    /// <inheritdoc />
    public bool IsAccessibleFrom(TestJvmMethod method, TestJvmType referencedType, TestJvmType caller) => IsAccessibleFrom(method.JavaMethod, referencedType.JavaType, caller.JavaType);

    /// <inheritdoc />
    public bool IsProtectedInOtherPackage(TestJvmMethod method, TestJvmType referencedType) => IsProtectedInOtherPackage(method.JavaMethod, referencedType.JavaType);

    /// <inheritdoc />
    public string? FindLoaderConstraintViolation(TestJvmMethod method, int constantIndex) => settings.LoaderConstraintViolation;

    /// <inheritdoc />
    public bool HasReplacedMethods(TestJvmClassMethod caller) => settings.ReplacedMethods != null;

    /// <inheritdoc />
    public TestJvmMethod? GetReplacement(TestJvmClassMethod caller, int constantIndex)
    {
        var constant = classFile.GetMethodref(constantIndex);
        foreach (var method in settings.ReplacedMethods!)
            if (method.Name == constant.Name && method.Signature == constant.Signature && method.DeclaringType == constant.GetClassType())
                return new(method);

        return null;
    }

    #endregion

}
