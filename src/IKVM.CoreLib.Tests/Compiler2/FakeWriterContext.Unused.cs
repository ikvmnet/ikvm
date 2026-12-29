using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Tests.CodeAnalysis;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <remarks>
/// This file has the members that the writer never asks for in the tests that run it alone.
/// </remarks>
readonly partial struct FakeWriterContext
{

    #region Well-known types

    /// <inheritdoc />
    public FakeType TypeOfByte => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfChar => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfShort => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfJavaLangString => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfJavaLangClass => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfJavaLangInvokeMethodHandle => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfJavaLangInvokeMethodType => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfCliSystemObject => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfCliSystemException => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType TypeOfVoid => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType LoadClass(string name) => throw new NotSupportedException();

    #endregion

    #region Types

    /// <inheritdoc />
    public string GetName(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public string GetDescriptor(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsPrimitive(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsFinal(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsAbstract(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsRemapped(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsClrType(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsMapUnsafeException(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeMethod GetMethod(FakeType type, string name, string descriptor, bool inherit) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType FindDeclaringType(FakeType type, string name, string descriptor) => throw new NotSupportedException();

    #endregion

    #region Classes

    /// <inheritdoc />
    public FakeType GetBaseType(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool HasUnloadableBaseType(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsSubTypeOf(FakeType type, FakeType baseType) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool ImplementsInterface(FakeType type, FakeType interfaceType) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool NamesInterface(FakeType type, FakeType interfaceType) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsAssignableTo(FakeType type, FakeType target) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType GetPublicBaseType(FakeType type) => throw new NotSupportedException();

    #endregion

    #region Arrays

    /// <inheritdoc />
    public FakeType GetComponentType(FakeType arrayType) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType MakeArrayType(FakeType componentType) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType CreateUnloadableType(string name) => throw new NotSupportedException();

    #endregion

    #region Settings

    /// <inheritdoc />
    public bool BindsDynamically => throw new NotSupportedException();

    /// <inheritdoc />
    public bool ChecksFinalStores => throw new NotSupportedException();

    #endregion

    #region Class

    /// <inheritdoc />
    public FakeType HostClass => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsInJavaLangInvoke => throw new NotSupportedException();

    #endregion

    #region Method

    /// <inheritdoc />
    public bool IsStaticInitializer(FakeClassMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public LineNumberTable GetLineNumberTable(FakeClassMethod method) => throw new NotSupportedException();

    #endregion

    #region Constants

    /// <inheritdoc />
    public bool IsLiveObject(StringConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public int GetInt32Bits(ConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public long GetInt64Bits(ConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public string GetString(StringConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public string GetUtf8(Utf8ConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public string GetConstantDescriptor(ConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public string GetConstantClassName(RefConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeField GetField(FieldrefConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType GetFieldType(FieldrefConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType GetDynamicConstantType(DynamicConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeMethod GetSpecialMethod(RefConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public int GetParameterCount(ConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType GetParameterType(ConstantHandle constant, int index) => throw new NotSupportedException();

    /// <inheritdoc />
    public MethodHandleKind GetMethodHandleKind(MethodHandleConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public RefConstantHandle GetMethodHandleReference(MethodHandleConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public MethodHandleConstantHandle GetBootstrapMethodHandle(InvokeDynamicConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public int GetBootstrapArgumentCount(InvokeDynamicConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public ConstantHandle GetBootstrapArgument(InvokeDynamicConstantHandle constant, int index) => throw new NotSupportedException();

    #endregion

    #region .NET types of Java types

    /// <inheritdoc />
    public bool IsInSameAssembly(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrType GetClrType(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrType TypeAsArrayType(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrType TypeAsBaseType(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrType TypeAsExceptionType(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrField GetGhostRefField(FakeType type) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrType GetDelegateType(ReadOnlySpan<FakeType> parameterTypes, FakeType returnType) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrType GetMethodTypeDelegate(InvokeDynamicConstantHandle constant) => throw new NotSupportedException();

    #endregion

    #region Code for Java types

    /// <inheritdoc />
    public void EmitConvStackTypeToSignatureType(FakeType type, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitConvSignatureTypeToStackType(FakeType type, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitCheckcast(FakeType type, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitAssertType(FakeType type, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitInstanceOf(FakeType type, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitBox(FakeType type, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitUnbox(FakeType type, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitClassLiteral(FakeType type, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitDynamicClassLiteral(FakeType type, ListingGenerator il, bool isLambdaForm) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitRunClassConstructor(FakeType type, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitThrow(FakeType type, ListingGenerator il, string? message) => throw new NotSupportedException();

    #endregion

    #region Fields

    /// <inheritdoc />
    public bool IsNil(FakeField field) => throw new NotSupportedException();

    /// <inheritdoc />
    public string GetName(FakeField field) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType GetDeclaringType(FakeField field) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType GetFieldType(FakeField field) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsStatic(FakeField field) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsProtected(FakeField field) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsFinal(FakeField field) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsAccessibleFrom(FakeField field, FakeType referencedType, FakeType caller) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsProtectedInOtherPackage(FakeField field, FakeType referencedType) => throw new NotSupportedException();

    /// <inheritdoc />
    public FieldAccessKind GetFieldAccessKind(FakeField field) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitGet(FakeField field, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitSet(FakeField field, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitSetWithoutBarrier(FakeField field, ListingGenerator il) => throw new NotSupportedException();

    #endregion

    #region Methods

    /// <inheritdoc />
    public string GetName(FakeMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public string GetDescriptor(FakeMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType GetDeclaringType(FakeMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsPrivate(FakeMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsProtected(FakeMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsAbstract(FakeMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsConstructor(FakeMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsVarArgs(FakeMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsFinalizeOrClone(FakeMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsProtectedInOtherPackage(FakeMethod method, FakeType referencedType) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitCallvirt(FakeMethod method, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitNewobj(FakeMethod constructor, ListingGenerator il) => throw new NotSupportedException();

    #endregion

    #region Methods that something else takes the place of

    /// <inheritdoc />
    public FakeMethod GetReplacement(FakeClassMethod caller, RefConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool EmitIntrinsic(FakeMethod method, ListingGenerator il, FakeClassMethod caller, IntrinsicArgument<FakeType>[] arguments, bool isExecutedOnce) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeType GetIntrinsicResultType(FakeMethod method, IntrinsicArgument<FakeType>[] arguments) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeMethod CreateMethodHandleMethod(RefConstantHandle constant, bool isLambdaForm) => throw new NotSupportedException();

    #endregion

    #region .NET

    /// <inheritdoc />
    public FakeClrMethod GetHelperMethod(HelperMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrType MakeJaggedArrayType(FakeClrType elementType, int dimensionCount) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrMethod GetDelegateConstructor(FakeClrType delegateType) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrMethod GetDelegateInvokeMethod(FakeClrType delegateType) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrMethod[] GetArgumentPackConstructors(FakeClrType delegateType) => throw new NotSupportedException();

    #endregion

    #region The class that is being written

    /// <inheritdoc />
    public void ReportError(in LinkageError error, FakeClassMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitCallerID(ListingGenerator il, bool isLambdaForm) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitHostCallerID(ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public void EmitLiveObject(StringConstantHandle constant, ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrField GetMethodTypeField(MethodTypeConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrField GetMethodTypeCacheField(MethodTypeConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrField GetMethodHandleCacheField(MethodHandleConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrField DefineDelegateField(FakeClrType delegateType) => throw new NotSupportedException();

    /// <inheritdoc />
    public FakeClrMethod DefineStub(ReadOnlySpan<FakeType> parameterTypes, FakeType returnType, bool takesAddress, out ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public CallSiteDefinition<ListingGenerator, FakeClrField, FakeClrMethod> DefineCallSite(FakeClrType delegateType, FakeType returnType) => throw new NotSupportedException();

    /// <inheritdoc />
    public void FinishMethod(ListingGenerator il) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool EmitLambdaMetafactory(InvokeDynamicConstantHandle constant, ListingGenerator il) => throw new NotSupportedException();

    #endregion

}
