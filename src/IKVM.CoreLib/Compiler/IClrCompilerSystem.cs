namespace IKVM.CoreLib.Compiler;

/// <summary>
/// What the bytecode compiler asks about .NET types and methods: those that compiled code refers to, and what can be made
/// from them. The compiler writes the code itself.
/// </summary>
/// <remarks>
/// <c>IJvmCompilerSystem</c> is for Java types, and also writes the code that works with them.
/// </remarks>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
internal interface IClrCompilerSystem<TClrType, TClrMethod>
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
    /// Gets the constructors of the containers that a delegate type takes its last arguments in, in the order in which they
    /// are called before the 'Invoke' method. There are none if it takes every argument itself.
    /// </summary>
    /// <remarks>
    /// A delegate type of the runtime has at most eight parameters. For more arguments, the last parameter is an
    /// <c>IKVM.Runtime.MHA</c>, a struct that holds eight of them, and the last of these can be another one.
    /// </remarks>
    TClrMethod[] GetPackedArgsConstructors(TClrType delegateType);

}
