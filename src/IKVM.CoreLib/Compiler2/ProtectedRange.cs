using System;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The instructions that one or more entries of the exception table cover, which have the same handler.
/// </summary>
/// <param name="Start">The index of the first instruction.</param>
/// <param name="End">The index after the last instruction.</param>
/// <param name="Entry">The index of the first of these entries.</param>
readonly record struct ProtectedRange(int Start, int End, int Entry) : IComparable<ProtectedRange>
{

    /// <inheritdoc />
    /// <remarks>
    /// The ranges are in the order in which they begin.
    /// </remarks>
    public int CompareTo(ProtectedRange other) => (Start, End, Entry).CompareTo((other.Start, other.End, other.Entry));

}
