using System;
using System.Collections.Generic;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

using IKVM.ByteCode;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Linking;
using IKVM.CoreLib.Verification;

namespace IKVM.Tests.Runtime;

using ClassFile = ClassFile<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;
using CodeInfo = CodeInfo<TestJvmTypeSystem, TestJavaType>;
using Method = Method<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;
using MethodVerifier = MethodVerifier<TestJvmTypeSystem, TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;

/// <summary>
/// A type system for the bytecode compiler that needs no booted runtime, no class loader and no reflection library. Its
/// Java side is the type system of the verifier's tests, and its .NET types and members are only what ILASM writes for
/// them.
/// </summary>
/// <remarks>
/// It answers what the tests ask so far. Every other member throws <see cref="NotSupportedException"/> with its name, so
/// that a test that reaches one shows what to add. It only verifies a method before it is compiled, where the runtime
/// also inlines subroutines, removes assertions, patches the use of missing members, untangles the exception table and
/// rewrites fault and finally blocks. So it refuses an exception table with more than one entry, and a handler that branches
/// or doesn't rethrow the exception.
/// </remarks>
readonly struct FakeCompilerSystem :
    IJvmCompilerSystem<FakeCompilingClass, TestJvmTypeSystem, TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod, FakeCodeEmitter, FakeClrType, FakeClrField, FakeClrMethod>,
    IClrCompilerSystem<FakeClrType, FakeClrMethod>
{

    readonly FakeContext _context;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="context">What the system compiles against.</param>
    public FakeCompilerSystem(FakeContext context)
    {
        _context = context ?? throw new ArgumentNullException(nameof(context));
    }

    static NotSupportedException Unsupported([CallerMemberName] string member = null) => new($"The fake type system does not support {member} yet.");

    #region Well-known types

    public TestJavaType TypeOfJavaLangObject => TestTypes.Object;

    public TestJavaType TypeOfJavaLangThrowable => TestTypes.Throwable;

    public TestJavaType TypeOfJavaLangString => TestTypes.String;

    public TestJavaType TypeOfJavaLangClass => TestTypes.Class;

    public TestJavaType TypeOfJavaLangInvokeMethodHandle => TestTypes.MethodHandle;

    public TestJavaType TypeOfJavaLangInvokeMethodType => TestTypes.MethodType;

    public TestJavaType TypeOfCliSystemObject => throw Unsupported();

    public TestJavaType TypeOfCliSystemException => throw Unsupported();

    public TestJavaType TypeOfVoid => TestTypes.PrimitiveVoid;

    public TestJavaType TypeOfBoolean => TestTypes.PrimitiveBoolean;

    public TestJavaType TypeOfByte => TestTypes.PrimitiveByte;

    public TestJavaType TypeOfChar => TestTypes.PrimitiveChar;

    public TestJavaType TypeOfShort => TestTypes.PrimitiveShort;

    public TestJavaType TypeOfInt => TestTypes.PrimitiveInt;

    public TestJavaType TypeOfLong => TestTypes.PrimitiveLong;

    public TestJavaType TypeOfFloat => TestTypes.PrimitiveFloat;

    public TestJavaType TypeOfDouble => TestTypes.PrimitiveDouble;

    public TestJavaType TypeOfVerifierNull => TestTypes.VerifierNull;

    public TestJavaType LoadClassCritical(string name) => name switch
    {
        // the errors that the code of an invalid method throws
        "java.lang.VerifyError" or "java.lang.ClassFormatError" => new(name, TestTypes.Error),
        _ => throw Unsupported(name),
    };

    #endregion

    #region Types

    public string GetSignatureName(TestJavaType type) => _context.Jvm.GetSignatureName(type);

    public bool IsUnloadable(TestJavaType type) => _context.Jvm.IsUnloadable(type);

    public bool IsPrimitive(TestJavaType type) => _context.Jvm.IsPrimitive(type);

    public bool IsNonPrimitiveValueType(TestJavaType type) => _context.Jvm.IsNonPrimitiveValueType(type);

    public bool IsInterface(TestJavaType type) => _context.Jvm.IsInterface(type);

    public bool IsInterfaceOrInterfaceArray(TestJavaType type) => _context.Jvm.IsInterfaceOrInterfaceArray(type);

    // the runtime compiles some interfaces, such as CharSequence, to value types
    public bool IsGhost(TestJavaType type) => IsInterface(type) ? throw Unsupported() : false;

    public bool IsGhostArray(TestJavaType type) => IsArray(type) && IsInterfaceOrInterfaceArray(type) ? throw Unsupported() : false;

    public bool IsArray(TestJavaType type) => type.ArrayRank > 0;

    public int GetArrayRank(TestJavaType type) => _context.Jvm.GetArrayRank(type);

    // the type of null is its own element type
    public TestJavaType GetElementType(TestJavaType type) => type == TestTypes.VerifierNull ? type : _context.Jvm.GetElementType(type);

    public bool IsFinal(TestJavaType type) => throw Unsupported();

    public bool IsRemapped(TestJavaType type) => throw Unsupported();

    public bool IsMapUnsafeException(TestJavaType type) => throw Unsupported();

    public bool IsSubTypeOf(TestJavaType type, TestJavaType baseType) => _context.Jvm.IsSubTypeOf(type, baseType);

    public bool IsAssignableTo(TestJavaType type, TestJavaType target) => _context.Jvm.IsAssignableTo(type, target);

    // all types are public
    public bool IsAccessibleFrom(TestJavaType type, TestJavaType other) => true;

    public TestJavaType GetPublicBaseType(TestJavaType type) => throw Unsupported();

    public TestJavaMethod GetMethod(TestJavaType type, string name, string signature, bool inherit) => _context.Jvm.GetMethod(type, name, signature, inherit);

    #endregion

    #region The .NET types of Java types

    public FakeClrType GetClrType(TestJavaType type) => _context.ClrTypes.TryGetValue(type, out var clrType) ? clrType : throw new NotSupportedException($"The fake type system has no .NET type for {type}.");

    public FakeClrType TypeAsSignatureType(TestJavaType type) => GetClrType(type);

    public FakeClrType TypeAsLocalOrStackType(TestJavaType type) => GetClrType(type);

    public FakeClrType TypeAsArrayType(TestJavaType type) => throw Unsupported();

    public FakeClrType TypeAsBaseType(TestJavaType type) => throw Unsupported();

    public FakeClrType TypeAsExceptionType(TestJavaType type) => throw Unsupported();

    public FakeClrField GetGhostRefField(TestJavaType type) => throw Unsupported();

    public FakeClrType CreateMethodHandleDelegateType(TestJavaType[] args, TestJavaType returnType) => throw Unsupported();

    public FakeClrType CreateDelegateTypeForLoadConstant(TestJavaType[] args, TestJavaType returnType) => throw Unsupported();

    #endregion

    #region Code for Java types

    public void EmitConvStackTypeToSignatureType(TestJavaType type, FakeCodeEmitter il, TestJavaType stackType)
    {
        // neither a primitive value nor a reference to a class needs a conversion
        if (IsInterfaceOrInterfaceArray(type) || IsNonPrimitiveValueType(type) || (stackType != null && IsUnloadable(stackType)))
            throw Unsupported();
    }

    public void EmitConvSignatureTypeToStackType(TestJavaType type, FakeCodeEmitter il)
    {
        // 'byte' is unsigned in signatures and signed on the stack
        if (type == TestTypes.PrimitiveByte)
            il.Emit(OpCodes.Conv_I1);
        else if (IsNonPrimitiveValueType(type))
            throw Unsupported();
    }

    public void EmitCheckcast(TestJavaType type, FakeCodeEmitter il) => throw Unsupported();

    public void EmitAssertType(TestJavaType type, FakeCodeEmitter il) => throw Unsupported();

    public void EmitInstanceOf(TestJavaType type, FakeCodeEmitter il) => throw Unsupported();

    public void EmitBox(TestJavaType type, FakeCodeEmitter il) => throw Unsupported();

    public void EmitUnbox(TestJavaType type, FakeCodeEmitter il) => throw Unsupported();

    public void EmitClassLiteral(TestJavaType type, FakeCodeEmitter il) => il.Emit(OpCodes.Call, FakeClrMethod.Static(_context.ClrTypes[TypeOfJavaLangClass], FakeClrType.Class("IKVM.Runtime.ClassLiteral`1").MakeGenericType(GetClrType(type)), "get_Value"));

    public void EmitRunClassConstructor(TestJavaType type, FakeCodeEmitter il) => throw Unsupported();

    public void EmitThrow(TestJavaType type, FakeCodeEmitter il, string message = null)
    {
        if (message != null)
            il.Emit(OpCodes.Ldstr, message);

        il.Emit(OpCodes.Newobj, FakeClrMethod.Instance(_context.ClrTypes[TypeOfVoid], FakeClrType.Class(type.Name), ".ctor", message == null ? [] : [_context.ClrTypes[TypeOfJavaLangString]]));
        il.Emit(OpCodes.Throw);
    }

    #endregion

    #region Members

    public string GetName(TestJavaMember member) => member.Name;

    public string GetSignature(TestJavaMember member) => member.Signature;

    public TestJavaType GetDeclaringType(TestJavaMember member) => member.DeclaringType;

    public bool IsStatic(TestJavaMember member) => (member.AccessFlags & ClassFileAccessFlags.Static) != 0;

    public bool IsPrivate(TestJavaMember member) => (member.AccessFlags & ClassFileAccessFlags.Private) != 0;

    public bool IsProtected(TestJavaMember member) => (member.AccessFlags & ClassFileAccessFlags.Protected) != 0;

    public bool IsFinal(TestJavaMember member) => (member.AccessFlags & ClassFileAccessFlags.Final) != 0;

    #endregion

    #region Fields

    /// <inheritdoc />
    /// <remarks>
    /// Not supported for <c>null</c>, which stands for a field that the test type system doesn't know.
    /// </remarks>
    public TestJavaType GetFieldType(TestJavaField field) => field != null ? field.FieldType : throw Unsupported();

    public void EmitGet(TestJavaField field, FakeCodeEmitter il) => throw Unsupported();

    public void EmitSet(TestJavaField field, FakeCodeEmitter il) => throw Unsupported();

    #endregion

    #region Methods

    public TestJavaType[] GetParameters(TestJavaMethod method) => method.Parameters;

    public TestJavaType GetReturnType(TestJavaMethod method) => method.ReturnType;

    /// <inheritdoc />
    /// <remarks>
    /// Not supported for <c>null</c>, which stands for a method that the test type system doesn't know.
    /// </remarks>
    public bool IsConstructor(TestJavaMethod method) => method != null ? method.Name == "<init>" : throw Unsupported();

    public bool IsFinalizeOrClone(TestJavaMethod method) => throw Unsupported();

    public bool IsDynamicOnly(TestJavaMethod method) => throw Unsupported();

    public bool HasCallerID(TestJavaMethod method) => throw Unsupported();

    public bool IsIntrinsic(TestJavaMethod method) => false;

    public void EnsureLinked(TestJavaMethod method, LoadMode mode) => _context.Jvm.EnsureLinked(method, mode);

    public TestJavaMethod[] GetReplacedMethods(TestJavaMethod method) => null;

    public CodeInfo AnalyzeMethod(TestJavaType host, TestJavaType type, TestJavaMethod method, ClassFile classFile, Method m, out UntangledExceptionTable exceptions, out List<string> hardErrors)
    {
        var verifier = new MethodVerifier(_context.Jvm, host, type, classFile, m, method.Parameters, method.ReturnType);
        verifier.Verify();
        var codeInfo = verifier.GetCodeInfo();

        if (m.ExceptionTable.Length > 1 || (m.ExceptionTable.Length == 1 && IsFaultBlock(codeInfo, m, m.ExceptionTable[0]) == false))
            throw Unsupported();

        exceptions = new UntangledExceptionTable(m.ExceptionTable);
        hardErrors = null;
        return codeInfo;
    }

    /// <summary>
    /// Gets whether the handler of an exception table entry follows its try block and runs straight to the instruction that
    /// rethrows the exception. Any other handler can be one that the runtime makes a catch block.
    /// </summary>
    static bool IsFaultBlock(CodeInfo codeInfo, Method m, ExceptionTableEntry entry)
    {
        // the verifier has no state for a handler that nothing leads to
        if (entry.HandlerIndex < entry.EndIndex || codeInfo.HasState(entry.HandlerIndex) == false)
            return false;

        var i = entry.HandlerIndex;
        while (OpCodeMetaData.GetFlowKind(m.Instructions[i].NormalizedOpCode) == OpCodeFlowControl.Next)
            i++;

        return m.Instructions[i].NormalizedOpCode == NormalizedOpCode.Athrow && codeInfo.GetRawStackType(i, 0).IsFaultBlockException;
    }

    public bool EmitIntrinsic(TestJavaMethod method, FakeCompilingClass compilingClass, FakeCodeEmitter il, CodeInfo codeInfo, int opcodeIndex, TestJavaMethod caller, ClassFile classFile, PassInstructions code, InstructionFlags[] flags) => throw Unsupported();

    public void EmitCall(TestJavaMethod method, FakeCodeEmitter il) => throw Unsupported();

    public void EmitCallvirt(TestJavaMethod method, FakeCodeEmitter il) => throw Unsupported();

    public void EmitNewobj(TestJavaMethod method, FakeCodeEmitter il) => throw Unsupported();

    public TestJavaMethod CreateMethodHandleMethod(FakeCompilingClass compilingClass, string name, string signature, TestJavaType returnType, TestJavaType[] args, bool lambdaFormCompiled) => throw Unsupported();

    public TestJavaMethod CreateStubMethod(TestJavaType declaringType, string name, string signature, TestJavaType returnType, TestJavaType[] args, bool isStatic, FakeClrMethod stub) => throw Unsupported();

    #endregion

    #region .NET types

    public FakeClrType GetCoreType(CoreType type) => _context.GetCoreType(type);

    public FakeClrMethod GetHelperMethod(HelperMethod method) => _context.GetHelperMethod(method);

    public FakeClrMethod GetHelperMethod(GenericHelperMethod method, FakeClrType typeArgument) => _context.GetHelperMethod(method, typeArgument);

    public FakeClrType MakeJaggedArrayType(FakeClrType elementType, int dimensions) => throw Unsupported();

    public FakeClrMethod GetDelegateInvokeMethod(FakeClrType delegateType) => throw Unsupported();

    public FakeClrMethod[] GetPackedArgsConstructors(FakeClrType delegateType) => throw Unsupported();

    #endregion

}
