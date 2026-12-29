namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The try blocks of a method. Each has a number, and is nested in another one or in the method itself, which is block 0.
/// </summary>
sealed class TryBlockTree
{

    /// <summary>
    /// The number of the block that stands for the method.
    /// </summary>
    public const int Method = 0;

    readonly TryBlock[] _blocks;

    /// <summary>
    /// The number of the innermost block that each instruction is in. It is empty if the method has no try block.
    /// </summary>
    readonly int[] _innermostBlocks;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="blocks">The blocks by their number. A block comes before those in it.</param>
    /// <param name="innermostBlocks">The number of the innermost block that each instruction is in, also for the end of the code.</param>
    public TryBlockTree(TryBlock[] blocks, int[] innermostBlocks)
    {
        _blocks = blocks;
        _innermostBlocks = innermostBlocks;
    }

    /// <summary>
    /// Gets the tree of a method without try blocks.
    /// </summary>
    public static TryBlockTree Empty { get; } = new([default], []);

    /// <summary>
    /// Gets the number of blocks with the method itself.
    /// </summary>
    public int Count => _blocks.Length;

    /// <summary>
    /// Gets a block.
    /// </summary>
    /// <param name="block"></param>
    /// <returns></returns>
    public ref readonly TryBlock this[int block] => ref _blocks[block];

    /// <summary>
    /// Gets the number of the innermost block that an instruction is in.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public int GetBlock(int index) => _innermostBlocks.Length == 0 ? Method : _innermostBlocks[index];

    /// <summary>
    /// Gets whether a try block begins or ends directly before an instruction.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool IsBorder(int index) => index > 0 && GetBlock(index - 1) != GetBlock(index);

    /// <summary>
    /// Gets whether an instruction is in a try block.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool IsInTryBlock(int index) => GetBlock(index) != Method;

    /// <summary>
    /// Gets whether one block is nested in another one, or is the same.
    /// </summary>
    /// <param name="outer"></param>
    /// <param name="inner"></param>
    /// <returns></returns>
    public bool Contains(int outer, int inner)
    {
        while (_blocks[inner].Depth > _blocks[outer].Depth)
            inner = _blocks[inner].Parent;

        return inner == outer;
    }

    /// <summary>
    /// Gets the innermost block that contains two others.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    public int GetCommonBlock(int first, int second)
    {
        // the one that lies deeper can't contain the other
        while (first != second)
            if (_blocks[first].Depth > _blocks[second].Depth)
                first = _blocks[first].Parent;
            else
                second = _blocks[second].Parent;

        return first;
    }

    /// <summary>
    /// Gets whether a try block ends if one instruction is executed after another one.
    /// </summary>
    /// <param name="source">The index of the first instruction.</param>
    /// <param name="target">The index of the second one.</param>
    /// <returns></returns>
    public bool LeavesTryBlock(int source, int target) => !Contains(GetBlock(source), GetBlock(target));

}
