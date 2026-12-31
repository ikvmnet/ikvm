using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Linking;
using IKVM.CoreLib.Verification;
using IKVM.Runtime;

namespace IKVM.Tests.Runtime;

using ClassFile = ClassFile<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;
using CodeInfo = CodeInfo<TestJvmTypeSystem, TestJavaType>;
using Method = Method<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;
using MethodVerifier = MethodVerifier<TestJvmTypeSystem, TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;

/// <summary>
/// A type system for the bytecode compiler that needs no booted runtime and no class loader. Its Java side is the type
/// system of the verifier's tests.
/// </summary>
/// <remarks>
/// It answers what the tests ask so far. Every other member throws <see cref="NotSupportedException"/> with its name, so
/// that a test that reaches one shows what to add. It only verifies a method before it is compiled, where the runtime
/// also removes assertions, patches the use of missing members and rewrites fault and finally blocks, so it refuses
/// methods with exception handlers.
/// </remarks>
readonly struct FakeCompilerSystem :
    IJvmCompilerSystem<FakeCompilingClass, TestJvmTypeSystem, TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>,
    IClrCompilerSystem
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

    /// <summary>
    /// Gets the exception for a member that the type system does not support yet.
    /// </summary>
    /// <param name="member">The name of the member, by default that of the caller.</param>
    static NotSupportedException Unsupported([CallerMemberName] string member = null) => new($"The fake type system does not support {member} yet.");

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
    public TestJavaType TypeOfCliSystemObject => throw Unsupported();

    /// <inheritdoc />
    public TestJavaType TypeOfCliSystemException => throw Unsupported();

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
    public TestJavaType LoadClassCritical(string name) => throw Unsupported();

    #endregion

    #region Types

    /// <inheritdoc />
    public string GetSignatureName(TestJavaType type) => _context.Jvm.GetSignatureName(type);

    /// <inheritdoc />
    public bool IsUnloadable(TestJavaType type) => _context.Jvm.IsUnloadable(type);

    /// <inheritdoc />
    public bool IsPrimitive(TestJavaType type) => _context.Jvm.IsPrimitive(type);

    /// <inheritdoc />
    public bool IsNonPrimitiveValueType(TestJavaType type) => _context.Jvm.IsNonPrimitiveValueType(type);

    /// <inheritdoc />
    public bool IsInterface(TestJavaType type) => _context.Jvm.IsInterface(type);

    /// <inheritdoc />
    public bool IsInterfaceOrInterfaceArray(TestJavaType type) => _context.Jvm.IsInterfaceOrInterfaceArray(type);

    /// <inheritdoc />
    /// <remarks>
    /// Not supported for an interface, because the runtime compiles some interfaces, such as 'java.lang.CharSequence',
    /// to value types.
    /// </remarks>
    public bool IsGhost(TestJavaType type) => IsInterface(type) ? throw Unsupported() : false;

    /// <inheritdoc />
    /// <remarks>
    /// Not supported for an array of an interface, for the reason that <see cref="IsGhost"/> gives.
    /// </remarks>
    public bool IsGhostArray(TestJavaType type) => IsArray(type) && IsInterfaceOrInterfaceArray(type) ? throw Unsupported() : false;

    /// <inheritdoc />
    public bool IsArray(TestJavaType type) => type.ArrayRank > 0;

    /// <inheritdoc />
    public int GetArrayRank(TestJavaType type) => _context.Jvm.GetArrayRank(type);

    /// <inheritdoc />
    public TestJavaType GetElementType(TestJavaType type) => type == TestTypes.VerifierNull ? type : _context.Jvm.GetElementType(type);

    /// <inheritdoc />
    public bool IsFinal(TestJavaType type) => throw Unsupported();

    /// <inheritdoc />
    public bool IsRemapped(TestJavaType type) => throw Unsupported();

    /// <inheritdoc />
    public bool IsMapUnsafeException(TestJavaType type) => throw Unsupported();

    /// <inheritdoc />
    public bool IsSubTypeOf(TestJavaType type, TestJavaType baseType) => _context.Jvm.IsSubTypeOf(type, baseType);

    /// <inheritdoc />
    public bool IsAssignableTo(TestJavaType type, TestJavaType target) => _context.Jvm.IsAssignableTo(type, target);

    /// <inheritdoc />
    public bool IsAccessibleFrom(TestJavaType type, TestJavaType other) => throw Unsupported();

    /// <inheritdoc />
    public TestJavaType GetPublicBaseType(TestJavaType type) => throw Unsupported();

    /// <inheritdoc />
    /// <remarks>
    /// Always <c>null</c>, because the test type system knows no methods.
    /// </remarks>
    public TestJavaMethod GetMethod(TestJavaType type, string name, string signature, bool inherit) => _context.Jvm.GetMethod(type, name, signature, inherit);

    #endregion

    #region The .NET types of Java types

    /// <inheritdoc />
    /// <remarks>
    /// The .NET types are those in <see cref="FakeContext.ClrTypes"/>.
    /// </remarks>
    public Type GetClrType(TestJavaType type) => _context.ClrTypes.TryGetValue(type, out var clrType) ? clrType : throw new NotSupportedException($"The fake type system has no .NET type for {type}.");

    /// <inheritdoc />
    public Type TypeAsSignatureType(TestJavaType type) => GetClrType(type);

    /// <inheritdoc />
    public Type TypeAsLocalOrStackType(TestJavaType type) => GetClrType(type);

    /// <inheritdoc />
    public Type TypeAsArrayType(TestJavaType type) => throw Unsupported();

    /// <inheritdoc />
    public Type TypeAsBaseType(TestJavaType type) => throw Unsupported();

    /// <inheritdoc />
    public Type TypeAsExceptionType(TestJavaType type) => throw Unsupported();

    /// <inheritdoc />
    public FieldInfo GetGhostRefField(TestJavaType type) => throw Unsupported();

    /// <inheritdoc />
    public Type CreateMethodHandleDelegateType(TestJavaType[] args, TestJavaType returnType) => throw Unsupported();

    /// <inheritdoc />
    public Type CreateDelegateTypeForLoadConstant(TestJavaType[] args, TestJavaType returnType) => throw Unsupported();

    #endregion

    #region Code for Java types

    /// <inheritdoc />
    public void EmitConvStackTypeToSignatureType(TestJavaType type, CodeEmitter il, TestJavaType stackType)
    {
        // neither a primitive value nor a reference to a class needs a conversion
        if (IsInterfaceOrInterfaceArray(type) || IsNonPrimitiveValueType(type) || (stackType != null && IsUnloadable(stackType)))
            throw Unsupported();
    }

    /// <inheritdoc />
    public void EmitConvSignatureTypeToStackType(TestJavaType type, CodeEmitter il)
    {
        // 'byte' is unsigned in signatures and signed on the stack
        if (type == TestTypes.PrimitiveByte)
            il.Emit(OpCodes.Conv_I1);
        else if (IsNonPrimitiveValueType(type))
            throw Unsupported();
    }

    /// <inheritdoc />
    public void EmitCheckcast(TestJavaType type, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitAssertType(TestJavaType type, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitInstanceOf(TestJavaType type, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitBox(TestJavaType type, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitUnbox(TestJavaType type, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitClassLiteral(TestJavaType type, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitRunClassConstructor(TestJavaType type, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitThrow(TestJavaType type, CodeEmitter il, string message = null) => throw Unsupported();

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
    public void EmitGet(TestJavaField field, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitSet(TestJavaField field, CodeEmitter il) => throw Unsupported();

    #endregion

    #region Methods

    /// <inheritdoc />
    public TestJavaType[] GetParameters(TestJavaMethod method) => method.Parameters;

    /// <inheritdoc />
    public TestJavaType GetReturnType(TestJavaMethod method) => method.ReturnType;

    /// <inheritdoc />
    public bool IsConstructor(TestJavaMethod method) => method.Name == "<init>";

    /// <inheritdoc />
    public bool IsFinalizeOrClone(TestJavaMethod method) => throw Unsupported();

    /// <inheritdoc />
    public bool IsDynamicOnly(TestJavaMethod method) => throw Unsupported();

    /// <inheritdoc />
    public bool HasCallerID(TestJavaMethod method) => throw Unsupported();

    /// <inheritdoc />
    /// <remarks>
    /// Always <c>false</c>, although the runtime has code of its own for calls of some methods.
    /// </remarks>
    public bool IsIntrinsic(TestJavaMethod method) => false;

    /// <inheritdoc />
    public void EnsureLinked(TestJavaMethod method, LoadMode mode) => _context.Jvm.EnsureLinked(method, mode);

    /// <inheritdoc />
    public TestJavaMethod[] GetReplacedMethods(TestJavaMethod method) => null;

    /// <inheritdoc />
    public CodeInfo AnalyzeMethod(TestJavaType host, TestJavaType type, TestJavaMethod method, ClassFile classFile, Method m, out UntangledExceptionTable exceptions, out List<string> hardErrors)
    {
        if (m.ExceptionTable.Length != 0)
            throw Unsupported();

        MethodVerifier verifier;
        try
        {
            verifier = new MethodVerifier(_context.Jvm, host, type, classFile, m, method.Parameters, method.ReturnType);
            verifier.Verify();
        }
        catch (Exception e) when (e is VerifyException or ClassFormatException)
        {
            // the compiler reports these and writes code that throws them, but the fake can't write that code yet
            throw new InvalidOperationException($"{method} does not verify: {e.Message}", e);
        }

        exceptions = new UntangledExceptionTable([]);
        hardErrors = null;
        return verifier.GetCodeInfo();
    }

    /// <inheritdoc />
    public bool EmitIntrinsic(TestJavaMethod method, FakeCompilingClass compilingClass, CodeEmitter il, CodeInfo codeInfo, int opcodeIndex, TestJavaMethod caller, ClassFile classFile, PassInstructions code, InstructionFlags[] flags, out bool callsOthers) => throw Unsupported();

    /// <inheritdoc />
    public void EmitCall(TestJavaMethod method, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitCallvirt(TestJavaMethod method, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitNewobj(TestJavaMethod method, CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public TestJavaMethod CreateMethodHandleMethod(FakeCompilingClass compilingClass, string name, string signature, TestJavaType returnType, TestJavaType[] args, bool lambdaFormCompiled) => throw Unsupported();

    /// <inheritdoc />
    public TestJavaMethod CreateStubMethod(TestJavaType declaringType, string name, string signature, TestJavaType returnType, TestJavaType[] args, bool isStatic, MethodInfo stub) => throw Unsupported();

    #endregion

    #region .NET types

    /// <inheritdoc />
    public Types Types => _context.Runtime.Types;

    /// <inheritdoc />
    public ByteCodeHelperMethods ByteCodeHelperMethods => _context.Runtime.ByteCodeHelperMethods;

    /// <inheritdoc />
    public CompilerFactory CompilerFactory => _context.Runtime.CompilerFactory;

    /// <inheritdoc />
    public IManagedTypeResolver Resolver => _context.Runtime.Resolver;

    /// <inheritdoc />
    public MethodInfo GetDelegateInvokeMethod(Type delegateType) => throw Unsupported();

    /// <inheritdoc />
    public ConstructorInfo[] GetPackedArgsConstructors(Type delegateType) => throw Unsupported();

    /// <inheritdoc />
    public ConstructorInfo GetDelegateConstructor(Type delegateType) => throw Unsupported();

    /// <inheritdoc />
    public CodeEmitterFactory CodeEmitterFactory => _context.Runtime.CodeEmitterFactory;

    /// <inheritdoc />
    public MethodBuilder DefineTypeInitializer(TypeBuilder typeBuilder) => throw Unsupported();

    #endregion

}
