using System.Collections.Generic;
using System.Diagnostics.CodeAnalysis;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Verification;

namespace IKVM.CoreLib.Compiler;

/// <summary>
/// What the bytecode compiler asks about Java types, fields and methods, whose representations are opaque handles: what they
/// are, which .NET types stand for them, and the code that works with them.
/// </summary>
/// <remarks>
/// <para>
/// <see cref="IClrCompilerSystem{TCodeEmitter, TClrType, TClrMethod}"/> is the same for .NET types. See
/// <see cref="IJvmLinkerSystem{TJvmType, TJvmMember, TJvmField, TJvmMethod}"/> for how the system interfaces relate and how to
/// implement one.
/// </para>
/// <para>
/// A value on the stack has the stack type of its Java type (<see cref="TypeAsLocalOrStackType"/>), except on its way to or
/// from a field or method, where it has the signature type (<see cref="TypeAsSignatureType"/>). The compiler converts with
/// <see cref="EmitConvStackTypeToSignatureType"/> before a store or a call, and with
/// <see cref="EmitConvSignatureTypeToStackType"/> after a load or a call, but not after <see cref="EmitNewobj"/>, which leaves
/// the stack type. The receiver of a method that a value type or a ghost interface declares is the address of the value.
/// </para>
/// <para>
/// An unloadable type could not be loaded when the method was compiled, and its values are plain objects. Members that need
/// the class itself must not be called for it, such as <see cref="GetClrType"/>, <see cref="IsInterface"/>,
/// <see cref="IsSubTypeOf"/> and <see cref="EmitCheckcast"/>, so ask <see cref="IsUnloadable"/> first.
/// </para>
/// </remarks>
/// <typeparam name="TCompilingClass">The class that is being written, which some members add to.</typeparam>
/// <typeparam name="TJvmVerifierSystem">The verifier's system, of the code info that the analysis of a method returns.</typeparam>
/// <typeparam name="TJvmLinkerSystem">The linker's system, of the class files that some members take.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TJvmMember">The common representation of JVM fields and methods.</typeparam>
/// <typeparam name="TJvmField">The representation of a JVM field.</typeparam>
/// <typeparam name="TJvmMethod">The representation of a JVM method.</typeparam>
/// <typeparam name="TCodeEmitter">The code emitter that code is written to.</typeparam>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
/// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
internal interface IJvmCompilerSystem<TCompilingClass, TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod>
    where TCompilingClass : class
    where TJvmVerifierSystem : struct, IJvmVerifierSystem<TJvmType>
    where TJvmLinkerSystem : struct, IJvmLinkerSystem<TJvmType, TJvmMember, TJvmField, TJvmMethod>
    where TJvmType : notnull
    where TJvmMember : class
    where TJvmField : class, TJvmMember
    where TJvmMethod : class, TJvmMember
    where TCodeEmitter : class
    where TClrType : notnull
    where TClrField : class
    where TClrMethod : class
{

    #region Well-known types

    /// <summary>
    /// Gets the type for 'java.lang.Object'.
    /// </summary>
    TJvmType TypeOfJavaLangObject { get; }

    /// <summary>
    /// Gets the type for 'java.lang.Throwable'.
    /// </summary>
    TJvmType TypeOfJavaLangThrowable { get; }

    /// <summary>
    /// Gets the type for 'java.lang.String'.
    /// </summary>
    TJvmType TypeOfJavaLangString { get; }

    /// <summary>
    /// Gets the type for 'java.lang.Class'.
    /// </summary>
    TJvmType TypeOfJavaLangClass { get; }

    /// <summary>
    /// Gets the type for 'java.lang.invoke.MethodHandle'.
    /// </summary>
    TJvmType TypeOfJavaLangInvokeMethodHandle { get; }

    /// <summary>
    /// Gets the type for 'java.lang.invoke.MethodType'.
    /// </summary>
    TJvmType TypeOfJavaLangInvokeMethodType { get; }

    /// <summary>
    /// Gets the type for 'cli.System.Object'.
    /// </summary>
    TJvmType TypeOfCliSystemObject { get; }

    /// <summary>
    /// Gets the type for 'cli.System.Exception'.
    /// </summary>
    TJvmType TypeOfCliSystemException { get; }

    /// <summary>
    /// Gets the type for 'void'.
    /// </summary>
    TJvmType TypeOfVoid { get; }

    /// <summary>
    /// Gets the type for 'boolean'.
    /// </summary>
    TJvmType TypeOfBoolean { get; }

    /// <summary>
    /// Gets the type for 'byte'.
    /// </summary>
    TJvmType TypeOfByte { get; }

    /// <summary>
    /// Gets the type for 'char'.
    /// </summary>
    TJvmType TypeOfChar { get; }

    /// <summary>
    /// Gets the type for 'short'.
    /// </summary>
    TJvmType TypeOfShort { get; }

    /// <summary>
    /// Gets the type for 'int'.
    /// </summary>
    TJvmType TypeOfInt { get; }

    /// <summary>
    /// Gets the type for 'long'.
    /// </summary>
    TJvmType TypeOfLong { get; }

    /// <summary>
    /// Gets the type for 'float'.
    /// </summary>
    TJvmType TypeOfFloat { get; }

    /// <summary>
    /// Gets the type for 'double'.
    /// </summary>
    TJvmType TypeOfDouble { get; }

    /// <summary>
    /// Gets the 'null' verifier type.
    /// </summary>
    TJvmType TypeOfVerifierNull { get; }

    /// <summary>
    /// Loads a class from the bootstrap class loader, which must succeed.
    /// </summary>
    TJvmType LoadClassCritical(string name);

    #endregion

    #region Types

    /// <summary>
    /// Gets whether there is no type, because the value is the default of <typeparamref name="TJvmType"/>.
    /// </summary>
    bool IsNil([NotNullWhen(false)] TJvmType? type);

    /// <summary>
    /// Gets whether two types are the same, which is also the case if both are nil. Unloadable types with the same name need not be the
    /// same.
    /// </summary>
    bool IsSameType(TJvmType? type, TJvmType? other);

    /// <summary>
    /// Gets the name of the type as it appears in a field descriptor, such as 'I' or 'Ljava/lang/String;' with dots in place of slashes.
    /// </summary>
    string GetSignatureName(TJvmType type);

    /// <summary>
    /// Gets whether the type is unloadable.
    /// </summary>
    bool IsUnloadable(TJvmType type);

    /// <summary>
    /// Gets whether the type is a primitive type, including 'void'.
    /// </summary>
    bool IsPrimitive(TJvmType type);

    /// <summary>
    /// Gets whether the type is a .NET value type that is neither a Java primitive type nor a ghost interface, which is
    /// compiled to a value type too.
    /// </summary>
    bool IsNonPrimitiveValueType(TJvmType type);

    /// <summary>
    /// Gets whether the type is an interface.
    /// </summary>
    bool IsInterface(TJvmType type);

    /// <summary>
    /// Gets whether the type is an interface, or an array whose innermost element type is an interface.
    /// </summary>
    bool IsInterfaceOrInterfaceArray(TJvmType type);

    /// <summary>
    /// Gets whether the type is a ghost interface: an interface that a .NET type has for Java, although it doesn't implement it in .NET.
    /// 'java.lang.CharSequence' is one, because Java's String is System.String.
    /// </summary>
    /// <remarks>
    /// .NET can't pass a System.String where such an interface is expected. So the interface is compiled to a value type with one field for the
    /// object (<see cref="GetGhostRefField"/>). Fields, parameters and results have this value type, the operand stack and arrays hold the plain
    /// object.
    /// </remarks>
    bool IsGhost(TJvmType type);

    /// <summary>
    /// Gets whether the type is an array of a ghost interface.
    /// </summary>
    bool IsGhostArray(TJvmType type);

    /// <summary>
    /// Gets whether the type is an array.
    /// </summary>
    bool IsArray(TJvmType type);

    /// <summary>
    /// Gets the number of dimensions of the type if it is an array, or zero.
    /// </summary>
    int GetArrayRank(TJvmType type);

    /// <summary>
    /// Gets the element type of an array type, which the JVM specification calls its component type. The type of null is its own element type:
    /// the compiler asks for it where code indexes an array that is null.
    /// </summary>
    TJvmType GetElementType(TJvmType type);

    /// <summary>
    /// Gets whether the type is final.
    /// </summary>
    bool IsFinal(TJvmType type);

    /// <summary>
    /// Gets whether the type is a Java class or interface that is mapped to an existing .NET type, such as
    /// 'java.lang.Throwable', or that .NET type as Java sees it, such as 'cli.System.Exception'.
    /// </summary>
    bool IsRemapped(TJvmType type);

    /// <summary>
    /// Gets whether the type is a .NET type as Java sees it, such as 'cli.System.Exception'.
    /// </summary>
    bool IsClrType(TJvmType type);

    /// <summary>
    /// Gets whether catching the type cannot be left to the CLR, because the exception may first need to be mapped.
    /// </summary>
    bool IsMapUnsafeException(TJvmType type);

    /// <summary>
    /// Gets whether <paramref name="type"/> is a sub type of <paramref name="baseType"/>.
    /// </summary>
    bool IsSubTypeOf(TJvmType type, TJvmType baseType);

    /// <summary>
    /// Gets whether a value of <paramref name="type"/> can be assigned to <paramref name="target"/>.
    /// </summary>
    bool IsAssignableTo(TJvmType type, TJvmType target);

    /// <summary>
    /// Gets whether <paramref name="type"/> is accessible from <paramref name="other"/>.
    /// </summary>
    bool IsAccessibleFrom(TJvmType type, TJvmType other);

    /// <summary>
    /// Gets whether <paramref name="other"/> can use what the type only has for its own package.
    /// </summary>
    bool IsPackageAccessibleFrom(TJvmType type, TJvmType other);

    /// <summary>
    /// Gets the type to use in place of <paramref name="type"/>, which is not public, where it is not accessible: its
    /// nearest public base type, or 'java.lang.Object' for an interface.
    /// </summary>
    TJvmType GetPublicBaseType(TJvmType type);

    /// <summary>
    /// Gets the method of the type with the given name and signature, or <c>null</c>, among the inherited methods as well
    /// if <paramref name="inherit"/> is set.
    /// </summary>
    TJvmMethod? GetMethod(TJvmType type, string name, string signature, bool inherit);

    #endregion

    #region The .NET types of Java types

    /// <summary>
    /// Gets the .NET type of the type itself, which an unloadable type does not have. The members below adjust it for
    /// signatures, locals and the stack, arrays, and catch clauses.
    /// </summary>
    TClrType GetClrType(TJvmType type);

    /// <summary>
    /// Gets the .NET type used for the type in signatures.
    /// </summary>
    TClrType TypeAsSignatureType(TJvmType type);

    /// <summary>
    /// Gets the .NET type used for the type in locals and on the stack.
    /// </summary>
    TClrType TypeAsLocalOrStackType(TJvmType type);

    /// <summary>
    /// Gets the .NET type that stands for the type in an array: as the element type, or for an array type, as the array
    /// itself. A ghost interface and an unloadable type are 'object' there.
    /// </summary>
    TClrType TypeAsArrayType(TJvmType type);

    /// <summary>
    /// Gets the .NET type that types derived from the type extend.
    /// </summary>
    TClrType TypeAsBaseType(TJvmType type);

    /// <summary>
    /// Gets the .NET type used to catch the type.
    /// </summary>
    TClrType TypeAsExceptionType(TJvmType type);

    /// <summary>
    /// Gets the field of the value type of a ghost interface that holds the reference.
    /// </summary>
    TClrField GetGhostRefField(TJvmType type);

    /// <summary>
    /// Gets the delegate type for a method handle with the given signature.
    /// </summary>
    TClrType CreateMethodHandleDelegateType(TJvmType[] args, TJvmType returnType);

    /// <summary>
    /// Gets the delegate type that represents a method type constant with the given signature.
    /// </summary>
    TClrType CreateDelegateTypeForLoadConstant(TJvmType[] args, TJvmType returnType);

    #endregion

    #region Code for Java types

    /// <summary>
    /// Converts the value on the stack, of <paramref name="stackType"/>, to the signature type of <paramref name="type"/>.
    /// </summary>
    /// <param name="stackType">The type of the value, or <c>null</c> if it is not known. An interface is checked at run time then.</param>
    void EmitConvStackTypeToSignatureType(TJvmType type, TCodeEmitter il, TJvmType? stackType);

    /// <summary>
    /// Converts the value on the stack from the signature type of <paramref name="type"/> to its stack type.
    /// </summary>
    void EmitConvSignatureTypeToStackType(TJvmType type, TCodeEmitter il);

    /// <summary>
    /// Casts the value on the stack to the type.
    /// </summary>
    void EmitCheckcast(TJvmType type, TCodeEmitter il);

    /// <summary>
    /// Casts the reference on the stack to the type, except that a failed cast throws an 'IncompatibleClassChangeError'.
    /// </summary>
    void EmitAssertType(TJvmType type, TCodeEmitter il);

    /// <summary>
    /// Tests whether the value on the stack is an instance of the type.
    /// </summary>
    void EmitInstanceOf(TJvmType type, TCodeEmitter il);

    /// <summary>
    /// Boxes the value on the stack, a value of the type.
    /// </summary>
    void EmitBox(TJvmType type, TCodeEmitter il);

    /// <summary>
    /// Unboxes the value on the stack to a value of the type.
    /// </summary>
    void EmitUnbox(TJvmType type, TCodeEmitter il);

    /// <summary>
    /// Loads the 'java.lang.Class' of the type.
    /// </summary>
    void EmitClassLiteral(TJvmType type, TCodeEmitter il);

    /// <summary>
    /// Runs the static initializer of the type.
    /// </summary>
    void EmitRunClassConstructor(TJvmType type, TCodeEmitter il);

    /// <summary>
    /// Throws a new instance of the type, an exception class.
    /// </summary>
    /// <param name="message">The argument of the constructor, or <c>null</c> to call the one without arguments.</param>
    void EmitThrow(TJvmType type, TCodeEmitter il, string? message = null);

    #endregion

    #region Members

    /// <summary>
    /// Gets the name of the member.
    /// </summary>
    string GetName(TJvmMember member);

    /// <summary>
    /// Gets the descriptor of the member.
    /// </summary>
    string GetSignature(TJvmMember member);

    /// <summary>
    /// Gets the type that declares the member.
    /// </summary>
    TJvmType GetDeclaringType(TJvmMember member);

    /// <summary>
    /// Gets whether the member is static.
    /// </summary>
    bool IsStatic(TJvmMember member);

    /// <summary>
    /// Gets whether the member is private.
    /// </summary>
    bool IsPrivate(TJvmMember member);

    /// <summary>
    /// Gets whether the member is protected.
    /// </summary>
    bool IsProtected(TJvmMember member);

    /// <summary>
    /// Gets whether the member is final.
    /// </summary>
    bool IsFinal(TJvmMember member);

    #endregion

    #region Fields

    /// <summary>
    /// Gets the type of the field.
    /// </summary>
    TJvmType GetFieldType(TJvmField field);

    /// <summary>
    /// Gets how .NET code loads and stores the field, which <see cref="EmitGet"/> and <see cref="EmitSet"/> write.
    /// </summary>
    FieldAccessKind GetFieldAccessKind(TJvmField field);

    /// <summary>
    /// Emits a load of the field.
    /// </summary>
    void EmitGet(TJvmField field, TCodeEmitter il);

    /// <summary>
    /// Emits a store to the field.
    /// </summary>
    void EmitSet(TJvmField field, TCodeEmitter il);

    /// <summary>
    /// Emits a store to the field, without the memory barrier after the one to a <see cref="FieldAccessKind.VolatileInstruction"/>. The
    /// compiler does that if another access to such a field follows.
    /// </summary>
    void EmitSetWithoutBarrier(TJvmField field, TCodeEmitter il);

    #endregion

    #region Methods

    /// <summary>
    /// Gets the parameter types of the method.
    /// </summary>
    TJvmType[] GetParameters(TJvmMethod method);

    /// <summary>
    /// Gets the return type of the method.
    /// </summary>
    TJvmType GetReturnType(TJvmMethod method);

    /// <summary>
    /// Gets whether the method is a constructor.
    /// </summary>
    bool IsConstructor(TJvmMethod method);

    /// <summary>
    /// Gets whether the method is declared with a variable number of arguments. The last parameter is an array for them then.
    /// </summary>
    bool IsVarArgs(TJvmMethod method);

    /// <summary>
    /// Gets whether the method has no code, so that no instruction can call it non-virtually.
    /// </summary>
    bool IsAbstract(TJvmMethod method);

    /// <summary>
    /// Gets whether the method is the protected 'finalize' or 'clone' of 'java.lang.Object' or 'java.lang.Throwable', a call
    /// to which may have to go to a more specific base type.
    /// </summary>
    bool IsFinalizeOrClone(TJvmMethod method);

    /// <summary>
    /// Gets whether the method can only be called through dynamic binding.
    /// </summary>
    bool IsDynamicOnly(TJvmMethod method);

    /// <summary>
    /// Gets whether calls to the method pass the caller's identity.
    /// </summary>
    bool HasCallerID(TJvmMethod method);

    /// <summary>
    /// Gets whether calls to the method may be replaced by inline code.
    /// </summary>
    bool IsIntrinsic(TJvmMethod method);

    /// <summary>
    /// Finds out whether two classes mean the same types with the names in the signature of a method (JVMS 5.3.4). If they do not, the JVM
    /// throws a 'LinkageError', and the importer stops.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="referencedType">The type that the constant names.</param>
    /// <param name="caller">The class that calls the method.</param>
    /// <param name="argTypes">The argument types that the caller means.</param>
    /// <param name="returnType">The return type that the caller means.</param>
    /// <returns>The message of the error, or <c>null</c> if they mean the same.</returns>
    string? FindLoaderConstraintViolation(TJvmMethod method, TJvmType referencedType, TJvmType caller, TJvmType[] argTypes, TJvmType returnType);

    /// <summary>
    /// Ensures the method is linked, linking it with the specified mode if it is not already.
    /// </summary>
    void EnsureLinked(TJvmMethod method, LoadMode mode);

    /// <summary>
    /// Gets the methods that replace calls which <paramref name="method"/>, the method being compiled, makes, or
    /// <c>null</c> if there are none. Each replaces the calls to the method with its declaring type, name and signature, and
    /// has to be linked before it is called.
    /// </summary>
    TJvmMethod[]? GetReplacedMethods(TJvmMethod method);

    /// <summary>
    /// Verifies and analyzes method <paramref name="m"/> of <paramref name="type"/>, and rewrites its instructions for the
    /// compiler.
    /// </summary>
    /// <remarks>
    /// The rewritten instructions can't be analyzed again, so two compilers need a class file each. An instruction that can
    /// only throw an error becomes a <see cref="NormalizedOpCode.StaticError"/>, and one that is bound at run time gets a
    /// 'Dynamic' or 'Privileged' opcode. A <see cref="NormalizedOpCode.GotoFinally"/> jumps over the copy of a finally block that
    /// javac writes for leaving the try block normally, so the compiler has to run the handler on that path as well. The entry
    /// of the handler in <paramref name="exceptions"/> is marked with <see cref="ExceptionTableEntry.IsFinally"/>.
    /// </remarks>
    /// <param name="host">The class that hosts <paramref name="type"/>, an anonymous class, or <c>null</c>.</param>
    /// <param name="exceptions">The exception table to compile with, in place of that of <paramref name="m"/>.</param>
    /// <param name="hardErrors">The messages that the <see cref="NormalizedOpCode.StaticError"/> instructions refer to, or <c>null</c> if there are none.</param>
    /// <exception cref="VerifyException">The method does not verify.</exception>
    /// <exception cref="ClassFormatException">The method is malformed.</exception>
    CodeInfo<TJvmVerifierSystem, TJvmType> AnalyzeMethod(TJvmType? host, TJvmType type, TJvmMethod method, ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> m, out UntangledExceptionTable exceptions, out List<string>? hardErrors);

    /// <summary>
    /// Emits inline code for the call to <paramref name="method"/> at <paramref name="opcodeIndex"/>, if there is any.
    /// </summary>
    /// <remarks>
    /// The arguments must be on the stack as the instructions before the call left them, not yet converted to signature types.
    /// An intrinsic may combine the call with the instructions around it, and then leaves on the stack what the next ones need
    /// instead of the method's result, such as a 'System.Type' for each side of 'a.getClass() == b.getClass()'. So the compiler
    /// has to emit the instructions in order, keep the stack of the JVM on that of the CLR, and not convert the result.
    /// </remarks>
    /// <param name="code">The instructions the compiler is emitting, of which an intrinsic may patch upcoming ones.</param>
    /// <param name="flags">The flags of the instructions. An intrinsic does not combine instructions across a branch target.</param>
    /// <returns><c>true</c> if code was emitted in place of the call.</returns>
    bool EmitIntrinsic(TJvmMethod method, TCompilingClass compilingClass, TCodeEmitter il, CodeInfo<TJvmVerifierSystem, TJvmType> codeInfo, int opcodeIndex, TJvmMethod caller, ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, PassInstructions code, InstructionFlags[] flags);

    /// <summary>
    /// Emits inline code for a call to <paramref name="method"/>, if there is any. The second compiler calls this one.
    /// </summary>
    /// <remarks>
    /// The arguments are on the stack, already converted to signature types. The code leaves the result there, as Java code works with it.
    /// </remarks>
    /// <param name="caller">The method that contains the call.</param>
    /// <param name="arguments">
    /// What is known about the arguments. The object of an instance method or a constructor comes first, but where a constructor creates the
    /// object, it is not on the stack yet.
    /// </param>
    /// <param name="isExecutedOnce">Whether the call cannot be executed several times while the calling method runs.</param>
    /// <returns><c>true</c> if code was emitted in place of the call.</returns>
    bool EmitIntrinsic(TJvmMethod method, TCompilingClass compilingClass, TCodeEmitter il, TJvmMethod caller, ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> classFile, IntrinsicArgument<TJvmType>[] arguments, bool isExecutedOnce);

    /// <summary>
    /// Gets the type of the object that the inline code for a call leaves on the stack, or nil if nothing more is known than what the
    /// signature of <paramref name="method"/> says.
    /// </summary>
    TJvmType? GetIntrinsicResultType(TJvmMethod method, IntrinsicArgument<TJvmType>[] arguments);

    /// <summary>
    /// Emits a non-virtual call to the method.
    /// </summary>
    void EmitCall(TJvmMethod method, TCodeEmitter il);

    /// <summary>
    /// Emits a virtual call to the method.
    /// </summary>
    void EmitCallvirt(TJvmMethod method, TCodeEmitter il);

    /// <summary>
    /// Emits the construction of an object with the method, a constructor.
    /// </summary>
    void EmitNewobj(TJvmMethod method, TCodeEmitter il);

    /// <summary>
    /// Creates the method through which a signature polymorphic method of 'java.lang.invoke.MethodHandle' is called.
    /// </summary>
    TJvmMethod CreateMethodHandleMethod(TCompilingClass compilingClass, string name, string signature, TJvmType returnType, TJvmType[] args, bool lambdaFormCompiled);

    /// <summary>
    /// Creates a method of <paramref name="declaringType"/> every call to which calls <paramref name="stub"/>.
    /// </summary>
    TJvmMethod CreateStubMethod(TJvmType declaringType, string name, string signature, TJvmType returnType, TJvmType[] args, bool isStatic, TClrMethod stub);

    #endregion

}
