namespace IKVM.Runtime;

/// <summary>
/// The comparisons with zero that a code emitter can branch on.
/// </summary>
enum CodeEmitterComparison
{

    /// <summary>
    /// The value is less than or equal to zero, as for <c>ifle</c>.
    /// </summary>
    LessOrEqual,

    /// <summary>
    /// The value is less than zero, as for <c>iflt</c>.
    /// </summary>
    LessThan,

    /// <summary>
    /// The value is greater than or equal to zero, as for <c>ifge</c>.
    /// </summary>
    GreaterOrEqual,

    /// <summary>
    /// The value is greater than zero, as for <c>ifgt</c>.
    /// </summary>
    GreaterThan,

}
