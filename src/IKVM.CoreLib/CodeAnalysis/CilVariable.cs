namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// A variable of the CIL: it holds one of the things that a local variable of the Java code is used for, or a value that the compiler needs
/// itself.
/// </summary>
/// <param name="Number"></param>
readonly record struct CilVariable(int Number)
{

    /// <summary>
    /// Its number in <see cref="CilVariables{TContext, TJvmType}"/>, or 0 if there is no variable.
    /// </summary>
    public readonly int Number = Number;

    /// <summary>
    /// Stands for no variable.
    /// </summary>
    public static CilVariable None => default;

    /// <summary>
    /// Gets whether there is no variable.
    /// </summary>
    public bool IsNone => Number == 0;

    /// <summary>
    /// Gets the variable of a parameter.
    /// </summary>
    /// <param name="index">The index of its argument. "This" is the first one.</param>
    /// <returns></returns>
    public static CilVariable FromParameter(int index) => new(index + 1);

    /// <summary>
    /// Gets whether this is a certain variable.
    /// </summary>
    /// <remarks>
    /// The one that the C# compiler generates is slower on .NET Framework.
    /// </remarks>
    /// <param name="other"></param>
    /// <returns></returns>
    public bool Equals(CilVariable other) => Number == other.Number;

    /// <inheritdoc />
    public override int GetHashCode() => Number;

}
