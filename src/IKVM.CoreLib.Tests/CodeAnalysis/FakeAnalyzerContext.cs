using System;
using System.Buffers;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// The surroundings of an analyzer that is tested alone: answers its questions from tables. The program has no interfaces.
/// </summary>
/// <param name="tables"></param>
/// <param name="version"></param>
readonly struct FakeAnalyzerContext(FakeTables tables, ClassFormatVersion version) : IMethodAnalyzerContext<FakeClassMethod, FakeType, FakeField, FakeMethod>
{

    #region Class

    /// <inheritdoc />
    public ClassFormatVersion Version => version;

    /// <inheritdoc />
    public FakeType CurrentClass => tables.CurrentClass;

    /// <inheritdoc />
    public FakeType HostClass => tables.CurrentClass;

    /// <inheritdoc />
    public bool EmitsSymbols => false;

    #endregion

    #region Method

    /// <inheritdoc />
    public bool IsStatic(FakeClassMethod method) => !method.IsConstructor;

    /// <inheritdoc />
    public bool IsConstructor(FakeClassMethod method) => method.IsConstructor;

    /// <inheritdoc />
    public int GetParameterCount(FakeClassMethod method) => method.ParameterTypes.Length;

    /// <inheritdoc />
    public FakeType GetParameterType(FakeClassMethod method, int index) => method.ParameterTypes[index];

    /// <inheritdoc />
    public FakeType GetReturnType(FakeClassMethod method) => IsNil(method.ReturnType) ? tables.Void : method.ReturnType;

    /// <inheritdoc />
    public int GetMaxStack(FakeClassMethod method) => method.MaxStack;

    /// <inheritdoc />
    public int GetMaxLocals(FakeClassMethod method) => method.MaxLocals;

    /// <inheritdoc />
    public ExceptionHandlerTable GetExceptionTable(FakeClassMethod method) => default;

    /// <inheritdoc />
    public ReadOnlySequence<byte>? GetStackMapTable(FakeClassMethod method) => method.StackMapTable is { } content ? new(content) : null;

    /// <inheritdoc />
    public LocalVariableTable GetLocalVariableTable(FakeClassMethod method) => default;

    #endregion

    #region Well-known types

    /// <inheritdoc />
    public FakeType TypeOfJavaLangObject => tables.Object;

    /// <inheritdoc />
    public FakeType TypeOfJavaLangThrowable => tables.Throwable;

    /// <inheritdoc />
    public FakeType TypeOfJavaLangString => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfJavaLangClass => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfJavaLangInvokeMethodHandle => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfJavaLangInvokeMethodType => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfBoolean => tables.Boolean;

    /// <inheritdoc />
    public FakeType TypeOfByte => tables.Byte;

    /// <inheritdoc />
    public FakeType TypeOfChar => tables.Char;

    /// <inheritdoc />
    public FakeType TypeOfShort => tables.Short;

    /// <inheritdoc />
    public FakeType TypeOfInt => tables.Int;

    /// <inheritdoc />
    public FakeType TypeOfLong => tables.Long;

    /// <inheritdoc />
    public FakeType TypeOfFloat => tables.Float;

    /// <inheritdoc />
    public FakeType TypeOfDouble => tables.Double;

    #endregion

    #region Types

    /// <inheritdoc />
    public bool IsNil(FakeType type) => type == default;

    /// <inheritdoc />
    public JvmTypeKind GetKind(FakeType type) => tables[type].Kind;

    /// <inheritdoc />
    public bool IsSameType(FakeType first, FakeType second) => first == second;

    /// <inheritdoc />
    public string GetName(FakeType type) => tables[type].Name;

    /// <inheritdoc />
    public string GetDescriptor(FakeType type) => tables.GetDescriptor(type);

    /// <inheritdoc />
    public bool IsUnloadable(FakeType type) => tables[type].IsUnloadable;

    /// <inheritdoc />
    public bool IsPrimitive(FakeType type) => tables[type].Kind != JvmTypeKind.Object;

    /// <inheritdoc />
    public bool IsInterface(FakeType type) => false;

    /// <inheritdoc />
    public bool IsNonPrimitiveValueType(FakeType type) => false;

    /// <inheritdoc />
    public FakeType GetBaseType(FakeType type) => tables[type].Superclass;

    /// <inheritdoc />
    public bool HasUnloadableBaseType(FakeType type) => false;

    /// <inheritdoc />
    public bool IsSubTypeOf(FakeType type, FakeType baseType) => type == baseType || !IsNil(tables[type].Superclass) && IsSubTypeOf(tables[type].Superclass, baseType);

    /// <inheritdoc />
    public bool ImplementsInterface(FakeType type, FakeType interfaceType) => false;

    /// <inheritdoc />
    public bool NamesInterface(FakeType type, FakeType interfaceType) => false;

    /// <inheritdoc />
    public bool IsAssignableTo(FakeType type, FakeType target) => IsSubTypeOf(type, target);

    /// <inheritdoc />
    public bool IsAccessibleFrom(FakeType type, FakeType caller) => !tables[type].IsHidden;

    /// <inheritdoc />
    public FakeType GetPublicBaseType(FakeType type) => tables[type].IsHidden ? GetPublicBaseType(tables[type].Superclass) : type;

    /// <inheritdoc />
    public FakeType GetComponentType(FakeType arrayType) => tables[arrayType].ComponentType;

    /// <inheritdoc />
    public FakeType MakeArrayType(FakeType componentType) => tables.AddArray(componentType);

    /// <inheritdoc />
    public FakeType CreateUnloadableType(string name) => tables.AddUnloadableClass(name);

    #endregion

    #region Constants

    /// <inheritdoc />
    public ConstantKind GetConstantKind(int constantIndex) => tables.GetConstant(constantIndex).Kind;

    /// <inheritdoc />
    public bool IsLiveObject(int constantIndex) => false;

    /// <inheritdoc />
    public string GetConstantName(int constantIndex) => tables.GetMember(constantIndex).Name;

    /// <inheritdoc />
    public FakeType GetClass(int constantIndex) => tables.GetConstant(constantIndex).Type;

    /// <inheritdoc />
    public FakeField GetField(int constantIndex) => new(tables.GetConstant(constantIndex).Member);

    /// <inheritdoc />
    public FakeType GetFieldType(int constantIndex) => tables.GetMember(constantIndex).Type;

    /// <inheritdoc />
    public bool IsDisabledAssertionStatus(int constantIndex) => constantIndex == tables.AssertionStatusConstant;

    /// <inheritdoc />
    public FakeMethod GetMethod(int constantIndex) => new(tables.GetConstant(constantIndex).Member);

    /// <inheritdoc />
    public int GetParameterCount(int constantIndex) => tables.GetMember(constantIndex).ParameterTypes.Length;

    /// <inheritdoc />
    public FakeType GetParameterType(int constantIndex, int index) => tables.GetMember(constantIndex).ParameterTypes[index];

    /// <inheritdoc />
    public FakeType GetReturnType(int constantIndex) => tables.GetMember(constantIndex).Type;

    #endregion

    #region Fields and methods

    /// <inheritdoc />
    public bool IsNil(FakeField field) => field == default;

    /// <inheritdoc />
    public bool IsNil(FakeMethod method) => method == default;

    /// <inheritdoc />
    public FakeType GetDeclaringType(FakeField field) => tables[field].DeclaringType;

    /// <inheritdoc />
    public FakeType GetFieldType(FakeField field) => tables[field].Type;

    /// <inheritdoc />
    public FakeType GetReturnType(FakeMethod method) => tables[method].Type;

    /// <inheritdoc />
    public bool IsProtectedInOtherPackage(FakeField field, FakeType referencedType) => false;

    /// <inheritdoc />
    public bool IsProtectedInOtherPackage(FakeMethod method, FakeType referencedType) => false;

    #endregion

}
