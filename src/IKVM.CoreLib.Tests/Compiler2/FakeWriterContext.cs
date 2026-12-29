using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Tests.CodeAnalysis;

using ConstantHandle = IKVM.ByteCode.ConstantHandle;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// The surroundings of a writer that is tested alone: answers its questions from tables. These are the answers that static methods without fields and
/// arrays need. All others throw an exception.
/// </summary>
/// <param name="tables"></param>
/// <param name="ignoresNopBeforeReturn">Whether the JIT makes a tail call in spite of a nop between the call and ret, as that of .NET Framework.</param>
readonly partial struct FakeWriterContext(FakeTables tables, bool ignoresNopBeforeReturn) : IMethodWriterContext<ListingGenerator, FakeClassMethod, FakeType, FakeField, FakeMethod, FakeClrType, FakeClrField, FakeClrMethod>
{

    #region Well-known types

    /// <inheritdoc />
    public FakeType CurrentClass => tables.CurrentClass;

    /// <inheritdoc />
    public FakeType TypeOfJavaLangObject => tables.Object;

    /// <inheritdoc />
    public FakeType TypeOfJavaLangThrowable => tables.Throwable;

    /// <inheritdoc />
    public FakeType TypeOfBoolean => tables.Boolean;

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
    public bool IsUnloadable(FakeType type) => tables[type].IsUnloadable;

    /// <inheritdoc />
    public bool IsInterface(FakeType type) => false;

    /// <inheritdoc />
    public bool IsNonPrimitiveValueType(FakeType type) => false;

    /// <inheritdoc />
    public bool IsInterfaceOrInterfaceArray(FakeType type) => false;

    /// <inheritdoc />
    public bool IsGhost(FakeType type) => false;

    /// <inheritdoc />
    public bool IsGhostArray(FakeType type) => false;

    #endregion

    #region Classes

    /// <inheritdoc />
    public bool IsAccessibleFrom(FakeType type, FakeType caller) => !tables[type].IsHidden;

    #endregion

    #region Settings

    /// <inheritdoc />
    public bool EmitsSymbols => false;

    /// <inheritdoc />
    public bool EmitsStackTraceInfo => false;

    /// <inheritdoc />
    public bool UsesExtendedPrecision => false;

    /// <inheritdoc />
    public bool IgnoresNopBeforeReturn => ignoresNopBeforeReturn;

    #endregion

    #region Class

    /// <inheritdoc />
    public ClassFormatVersion Version => ClassFormatVersion.Java5;

    #endregion

    #region Method

    /// <inheritdoc />
    public bool IsStatic(FakeClassMethod method) => true;

    /// <inheritdoc />
    public bool IsConstructor(FakeClassMethod method) => false;

    /// <inheritdoc />
    public bool IsSynchronized(FakeClassMethod method) => false;

    /// <inheritdoc />
    public bool IsLambdaForm(FakeClassMethod method) => false;

    /// <inheritdoc />
    public int GetParameterCount(FakeClassMethod method) => method.ParameterTypes.Length;

    /// <inheritdoc />
    public FakeType GetParameterType(FakeClassMethod method, int index) => method.ParameterTypes[index];

    /// <inheritdoc />
    public FakeType GetReturnType(FakeClassMethod method) => IsNil(method.ReturnType) ? tables.Void : method.ReturnType;

    #endregion

    #region Constants

    /// <inheritdoc />
    public string GetConstantName(ConstantHandle constant) => tables.GetMember(constant).Name;

    /// <inheritdoc />
    public FakeType GetClass(ClassConstantHandle constant) => tables[constant].Type;

    /// <inheritdoc />
    public FakeType GetClass(RefConstantHandle constant) => tables[constant].Type;

    /// <inheritdoc />
    public FakeMethod GetMethod(RefConstantHandle constant) => new(tables[constant].Member);

    /// <inheritdoc />
    public FakeType GetReturnType(ConstantHandle constant) => tables.GetMember(constant).Type;

    #endregion

    #region .NET types of Java types

    /// <inheritdoc />
    public FakeClrType TypeAsSignatureType(FakeType type) => new(tables[type].Name);

    /// <inheritdoc />
    public FakeClrType TypeAsLocalOrStackType(FakeType type) => new(tables[type].Name);

    #endregion

    #region Methods

    /// <inheritdoc />
    public bool IsNil(FakeMethod method) => method == default;

    /// <inheritdoc />
    public int GetParameterCount(FakeMethod method) => tables[method].ParameterTypes.Length;

    /// <inheritdoc />
    public FakeType GetParameterType(FakeMethod method, int index) => tables[method].ParameterTypes[index];

    /// <inheritdoc />
    public FakeType GetReturnType(FakeMethod method) => tables[method].Type;

    /// <inheritdoc />
    public bool IsStatic(FakeMethod method) => true;

    /// <inheritdoc />
    public bool IsDynamicOnly(FakeMethod method) => false;

    /// <inheritdoc />
    public bool HasCallerID(FakeMethod method) => false;

    /// <inheritdoc />
    public bool IsAccessibleFrom(FakeMethod method, FakeType referencedType, FakeType caller) => true;

    /// <inheritdoc />
    public string? FindLoaderConstraintViolation(FakeMethod method, RefConstantHandle constant) => null;

    /// <inheritdoc />
    public void EmitCall(FakeMethod method, ListingGenerator il) => il.Emit(ILOpCode.Call, new FakeClrMethod(tables[method].Name));

    #endregion

    #region Methods that something else takes the place of

    /// <inheritdoc />
    public bool HasReplacedMethods(FakeClassMethod caller) => false;

    /// <inheritdoc />
    public bool IsIntrinsic(FakeMethod method) => false;

    #endregion

    #region .NET

    /// <inheritdoc />
    public bool IsSameClrType(FakeClrType first, FakeClrType second) => first == second;

    /// <inheritdoc />
    public FakeClrType GetCoreType(CoreType type) => new(type.ToString());

    /// <inheritdoc />
    public FakeClrMethod GetHelperMethod(GenericHelperMethod method, FakeClrType typeArgument) => new($"{method}<{typeArgument.Name}>");

    #endregion

}
