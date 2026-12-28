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
    /// Emits a call to the 'Invoke' method of a delegate type, after packing the arguments that the delegate type takes in a
    /// container. Where they are packed already, call <see cref="GetDelegateInvokeMethod"/>'s method instead.
    /// </summary>
    void EmitCallDelegateInvokeMethod(TClrType delegateType, TCodeEmitter il);

}
