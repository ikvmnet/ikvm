using System;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The instructions that belong to a subroutine, or to the code around all subroutines.
/// </summary>
sealed class SubroutineBody
{

    readonly JvmCode _code;

    /// <summary>
    /// For each instruction beginning with <see cref="Start"/> whether it belongs to the subroutine.
    /// </summary>
    readonly bool[] _contains;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="contains">For each instruction whether it belongs to the subroutine.</param>
    public SubroutineBody(JvmCode code, ReadOnlySpan<bool> contains)
    {
        _code = code;

        int start = 0, end = contains.Length;
        while (start < end && !contains[start])
            start++;

        while (start < end && !contains[end - 1])
            end--;

        _contains = contains.Slice(start, end - start).ToArray();

        Start = start;
        End = end > start && code[end - 1].CanFallThrough ? end + 1 : end;
    }

    /// <summary>
    /// Gets the index of the first instruction.
    /// </summary>
    public int Start { get; }

    /// <summary>
    /// Gets the index after the last instruction, or after the one that it falls through to.
    /// </summary>
    public int End { get; }

    /// <summary>
    /// Gets whether an instruction belongs to the subroutine.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool Contains(int index) => (uint)(index - Start) < (uint)_contains.Length && _contains[index - Start];

    /// <summary>
    /// Gets whether an instruction doesn't belong to the subroutine, although the one before it does and falls through to it.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool FallsThroughTo(int index) => !Contains(index) && Contains(index - 1) && _code[index - 1].CanFallThrough;

}
