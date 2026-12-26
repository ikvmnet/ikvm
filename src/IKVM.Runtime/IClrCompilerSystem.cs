using System;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

/// <summary>
/// What the bytecode compiler asks about .NET types and methods: those that compiled code refers to, and what can be made
/// from them. The compiler writes the code itself.
/// </summary>
/// <remarks>
/// <see cref="IJvmCompilerSystem{TCompilingClass, TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod}"/>
/// is for Java types, and also writes the code that works with them.
/// </remarks>
internal interface IClrCompilerSystem
{

    /// <summary>
    /// Gets the well-known .NET types.
    /// </summary>
    Types Types { get; }

    /// <summary>
    /// Gets the helper methods compiled code calls.
    /// </summary>
    ByteCodeHelperMethods ByteCodeHelperMethods { get; }

    /// <summary>
    /// Gets the methods of the runtime that compiled code calls for exceptions and object lifetime.
    /// </summary>
    CompilerFactory CompilerFactory { get; }

    /// <summary>
    /// Gets the resolver of .NET types.
    /// </summary>
    IManagedTypeResolver Resolver { get; }

    /// <summary>
    /// Gets the 'Invoke' method of a delegate type.
    /// </summary>
    MethodInfo GetDelegateInvokeMethod(Type delegateType);

    /// <summary>
    /// Gets the constructors of the containers that a delegate type takes its last arguments in, in the order in which they
    /// are called before the 'Invoke' method. There are none if it takes every argument itself.
    /// </summary>
    /// <remarks>
    /// A delegate type of the runtime has at most eight parameters. For more arguments, the last parameter is an
    /// <c>IKVM.Runtime.MHA</c>, a struct that holds eight of them, and the last of these can be another one.
    /// </remarks>
    ConstructorInfo[] GetPackedArgsConstructors(Type delegateType);

    /// <summary>
    /// Gets the constructor of a delegate type.
    /// </summary>
    ConstructorInfo GetDelegateConstructor(Type delegateType);

    /// <summary>
    /// Gets the factory of code emitters for the helper methods the compiler defines.
    /// </summary>
    CodeEmitterFactory CodeEmitterFactory { get; }

    /// <summary>
    /// Defines the static initializer of <paramref name="typeBuilder"/>.
    /// </summary>
    MethodBuilder DefineTypeInitializer(TypeBuilder typeBuilder);

}
