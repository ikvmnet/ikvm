namespace IKVM.Runtime;

/// <summary>
/// A local of a method that a code emitter writes, with its .NET type.
/// </summary>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
sealed class CodeEmitterLocal<TClrType> : CodeEmitterLocal
    where TClrType : notnull
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="type"></param>
    internal CodeEmitterLocal(TClrType type)
    {
        LocalType = type;
    }

    /// <summary>
    /// Gets the type of the local.
    /// </summary>
    internal TClrType LocalType { get; }

}
