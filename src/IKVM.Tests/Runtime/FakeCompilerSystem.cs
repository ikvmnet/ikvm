using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Symbols;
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

    public TestJavaType LoadClassCritical(string name) => throw Unsupported();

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

    public bool IsAccessibleFrom(TestJavaType type, TestJavaType other) => throw Unsupported();

    public TestJavaType GetPublicBaseType(TestJavaType type) => throw Unsupported();

    public TestJavaMethod GetMethod(TestJavaType type, string name, string signature, bool inherit) => _context.Jvm.GetMethod(type, name, signature, inherit);

    #endregion

    #region The .NET types of Java types

    public Type GetClrType(TestJavaType type) => _context.ClrTypes.TryGetValue(type, out var clrType) ? clrType : throw new NotSupportedException($"The fake type system has no .NET type for {type}.");

    public Type TypeAsSignatureType(TestJavaType type) => GetClrType(type);

    public Type TypeAsLocalOrStackType(TestJavaType type) => GetClrType(type);

    public Type TypeAsArrayType(TestJavaType type) => throw Unsupported();

    public Type TypeAsBaseType(TestJavaType type) => throw Unsupported();

    public Type TypeAsExceptionType(TestJavaType type) => throw Unsupported();

    public FieldInfo GetGhostRefField(TestJavaType type) => throw Unsupported();

    public Type CreateMethodHandleDelegateType(TestJavaType[] args, TestJavaType returnType) => throw Unsupported();

    public Type CreateDelegateTypeForLoadConstant(TestJavaType[] args, TestJavaType returnType) => throw Unsupported();

    #endregion

    #region Code for Java types

    public void EmitConvStackTypeToSignatureType(TestJavaType type, CodeEmitter il, TestJavaType stackType)
    {
        // neither a primitive value nor a reference to a class needs a conversion
        if (IsInterfaceOrInterfaceArray(type) || IsNonPrimitiveValueType(type) || (stackType != null && IsUnloadable(stackType)))
            throw Unsupported();
    }

    public void EmitConvSignatureTypeToStackType(TestJavaType type, CodeEmitter il)
    {
        // 'byte' is unsigned in signatures and signed on the stack
        if (type == TestTypes.PrimitiveByte)
            il.Emit(OpCodes.Conv_I1);
        else if (IsNonPrimitiveValueType(type))
            throw Unsupported();
    }

    public void EmitCheckcast(TestJavaType type, CodeEmitter il) => throw Unsupported();

    public void EmitAssertType(TestJavaType type, CodeEmitter il) => throw Unsupported();

    public void EmitInstanceOf(TestJavaType type, CodeEmitter il) => throw Unsupported();

    public void EmitBox(TestJavaType type, CodeEmitter il) => throw Unsupported();

    public void EmitUnbox(TestJavaType type, CodeEmitter il) => throw Unsupported();

    public void EmitClassLiteral(TestJavaType type, CodeEmitter il) => throw Unsupported();

    public void EmitRunClassConstructor(TestJavaType type, CodeEmitter il) => throw Unsupported();

    public void EmitThrow(TestJavaType type, CodeEmitter il, string message = null) => throw Unsupported();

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

    public TestJavaType GetFieldType(TestJavaField field) => field.FieldType;

    public void EmitGet(TestJavaField field, CodeEmitter il) => throw Unsupported();

    public void EmitSet(TestJavaField field, CodeEmitter il) => throw Unsupported();

    #endregion

    #region Methods

    public TestJavaType[] GetParameters(TestJavaMethod method) => method.Parameters;

    public TestJavaType GetReturnType(TestJavaMethod method) => method.ReturnType;

    public bool IsConstructor(TestJavaMethod method) => method.Name == "<init>";

    public bool IsFinalizeOrClone(TestJavaMethod method) => throw Unsupported();

    public bool IsDynamicOnly(TestJavaMethod method) => throw Unsupported();

    public bool HasCallerID(TestJavaMethod method) => throw Unsupported();

    public bool IsIntrinsic(TestJavaMethod method) => false;

    public void EnsureLinked(TestJavaMethod method, LoadMode mode) => _context.Jvm.EnsureLinked(method, mode);

    public TestJavaMethod[] GetReplacedMethods(TestJavaMethod method) => null;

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

    public bool EmitIntrinsic(TestJavaMethod method, FakeCompilingClass compilingClass, CodeEmitter il, CodeInfo codeInfo, int opcodeIndex, TestJavaMethod caller, ClassFile classFile, PassInstructions code, InstructionFlags[] flags) => throw Unsupported();

    public void EmitCall(TestJavaMethod method, CodeEmitter il) => throw Unsupported();

    public void EmitCallvirt(TestJavaMethod method, CodeEmitter il) => throw Unsupported();

    public void EmitNewobj(TestJavaMethod method, CodeEmitter il) => throw Unsupported();

    public TestJavaMethod CreateMethodHandleMethod(FakeCompilingClass compilingClass, string name, string signature, TestJavaType returnType, TestJavaType[] args, bool lambdaFormCompiled) => throw Unsupported();

    public TestJavaMethod CreateStubMethod(TestJavaType declaringType, string name, string signature, TestJavaType returnType, TestJavaType[] args, bool isStatic, MethodInfo stub) => throw Unsupported();

    #endregion

    #region .NET types

    public Types Types => _context.Runtime.Types;

    public ByteCodeHelperMethods ByteCodeHelperMethods => _context.Runtime.ByteCodeHelperMethods;

    public CompilerFactory CompilerFactory => _context.Runtime.CompilerFactory;

    public ISymbolResolver Resolver => _context.Runtime.Resolver;

    public MethodInfo ArrayCloneMethod => throw Unsupported();

    public MethodInfo GetDelegateInvokeMethod(Type delegateType) => throw Unsupported();

    public ConstructorInfo GetDelegateConstructor(Type delegateType) => throw Unsupported();

    public void EmitCallDelegateInvokeMethod(Type delegateType, CodeEmitter il) => throw Unsupported();

    public CodeEmitterFactory CodeEmitterFactory => _context.Runtime.CodeEmitterFactory;

    public MethodBuilder DefineTypeInitializer(TypeBuilder typeBuilder) => throw Unsupported();

    #endregion

}
