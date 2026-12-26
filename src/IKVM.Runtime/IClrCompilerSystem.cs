using System;

using IKVM.CoreLib.Symbols;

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
/// What the bytecode compiler asks about .NET types and methods: those that compiled code refers to, what can be made from
/// them, and the code that works with them.
/// </summary>
/// <remarks>
/// <see cref="IJvmCompilerSystem{TCompilingClass, TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod}"/>
/// is the same for Java types.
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
    ISymbolResolver Resolver { get; }

    /// <summary>
    /// Gets the method that clones an array.
    /// </summary>
    MethodInfo ArrayCloneMethod { get; }

    /// <summary>
    /// Gets the 'Invoke' method of a delegate type.
    /// </summary>
    MethodInfo GetDelegateInvokeMethod(Type delegateType);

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

    /// <summary>
    /// Emits a call to the 'Invoke' method of a delegate type, after packing the arguments that the delegate type takes in a
    /// container. Where they are packed already, call <see cref="GetDelegateInvokeMethod"/>'s method instead.
    /// </summary>
    void EmitCallDelegateInvokeMethod(Type delegateType, CodeEmitter il);

}
