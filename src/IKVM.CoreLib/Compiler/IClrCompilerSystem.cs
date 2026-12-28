using System.Collections.Generic;

namespace IKVM.CoreLib.Compiler;

/// <summary>
/// What the bytecode compiler asks about .NET types and methods: those that compiled code refers to, what can be made from
/// them, and the code that works with them.
/// </summary>
/// <remarks>
/// <c>IJvmCompilerSystem</c> is the same for Java types.
/// </remarks>
/// <typeparam name="TCodeEmitter">The code emitter that code is written to.</typeparam>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
internal interface IClrCompilerSystem<TCodeEmitter, TClrType, TClrMethod>
    where TCodeEmitter : class
    where TClrType : notnull
    where TClrMethod : class
{

    /// <summary>
    /// Gets a type of the base class library.
    /// </summary>
    TClrType GetCoreType(CoreType type);

    /// <summary>
    /// Gets a method of the runtime or of the base class library.
    /// </summary>
    TClrMethod GetHelperMethod(HelperMethod method);

    /// <summary>
    /// Gets a generic method of the runtime, instantiated with <paramref name="typeArgument"/>.
    /// </summary>
    TClrMethod GetHelperMethod(GenericHelperMethod method, TClrType typeArgument);

    /// <summary>
    /// Gets the .NET type of a Java array: nested one-dimensional arrays, such as <c>T[][]</c> for two dimensions. The
    /// result for the same arguments has to be equal, because an emitter reuses a temporary local for an equal type.
    /// </summary>
    TClrType MakeJaggedArrayType(TClrType elementType, int dimensions);

    /// <summary>
    /// Gets the 'Invoke' method of a delegate type.
    /// </summary>
    TClrMethod GetDelegateInvokeMethod(TClrType delegateType);

    /// <summary>
    /// Gets the constructors that pack the last arguments of a delegate type into containers, because a delegate type cannot have so many
    /// parameters. They have to be called one after the other before the 'Invoke' method, and usually there are none.
    /// </summary>
    IReadOnlyList<TClrMethod> GetArgumentPackConstructors(TClrType delegateType);

    /// <summary>
    /// Gets whether the JIT compiler computes with more precision than a float or a double has, so that every result has to be rounded
    /// (ECMA-335 I.12.1.3). The one of .NET Framework does on 32-bit systems.
    /// </summary>
    bool UsesExtendedPrecision { get; }

    /// <summary>
    /// Gets whether the JIT compiler makes a tail call of a call even if a 'nop', or a 'pop' of the result, stands between the call and
    /// 'ret'. The one of .NET Framework does on 64-bit systems.
    /// </summary>
    bool IgnoresNopBeforeReturn { get; }

    /// <summary>
    /// Emits a call to the 'Invoke' method of a delegate type, after packing the arguments that the delegate type takes in a
    /// container. Where they are packed already, call <see cref="GetDelegateInvokeMethod"/>'s method instead.
    /// </summary>
    void EmitCallDelegateInvokeMethod(TClrType delegateType, TCodeEmitter il);

}
