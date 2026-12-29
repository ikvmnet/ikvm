namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The instructions that belong to a subroutine, or to the code around all subroutines.
/// </summary>
sealed class SubroutineBody
{

    /// <summary>
    /// Stands for the code around all subroutines.
    /// </summary>
    public const int Main = -1;

    /// <summary>
    /// Stands for the code that is never executed.
    /// </summary>
    public const int Unreachable = -2;

    readonly JvmCode _code;

    /// <summary>
    /// For each instruction the subroutine that it belongs to. All bodies of a method have the same array.
    /// </summary>
    readonly int[] _owners;

    /// <summary>
    /// What the instructions of this body have in <see cref="_owners"/>.
    /// </summary>
    readonly int _owner;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="owners">For each instruction the subroutine that it belongs to: the index of its first instruction, <see cref="Main"/> or
    /// <see cref="Unreachable"/>.</param>
    /// <param name="owner">The subroutine, or <see cref="Main"/>.</param>
    public SubroutineBody(JvmCode code, int[] owners, int owner)
    {
        _code = code;
        _owners = owners;
        _owner = owner;

        int start = 0, end = owners.Length;
        while (start < end && owners[start] != owner)
            start++;

        while (start < end && owners[end - 1] != owner)
            end--;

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
    public bool Contains(int index) => (uint)index < (uint)_owners.Length && _owners[index] == _owner;

    /// <summary>
    /// Gets whether an instruction doesn't belong to the subroutine, although the one before it does and falls through to it.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool FallsThroughTo(int index) => !Contains(index) && Contains(index - 1) && _code[index - 1].CanFallThrough;

}
