using System;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The results that the comparison of two values can have.
/// </summary>
[Flags]
enum ComparisonResults : byte
{

    /// <summary>
    /// The first value is less than the second one.
    /// </summary>
    Less = 1,

    /// <summary>
    /// Both values are equal.
    /// </summary>
    Equal = 2,

    /// <summary>
    /// The first value is greater than the second one.
    /// </summary>
    Greater = 4,

    /// <summary>
    /// One of the values is a NaN, so they can't be compared.
    /// </summary>
    Unordered = 8,

    /// <summary>
    /// The values are ordered, but different.
    /// </summary>
    LessOrGreater = Less | Greater,

    /// <summary>
    /// All results that integers can have.
    /// </summary>
    Ordered = Less | Equal | Greater,

    /// <summary>
    /// All results that floating-point numbers can have.
    /// </summary>
    Any = Ordered | Unordered,

}
