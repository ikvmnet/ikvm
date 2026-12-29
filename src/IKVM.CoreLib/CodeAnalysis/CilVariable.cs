namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What becomes a local variable or an argument of the CIL. The analyzer makes one for each store into a local variable of the Java code, and one for
/// each value that is on the operand stack at a merge point.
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
