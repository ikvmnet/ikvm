using System.Collections.Generic;

using IKVM.CoreLib.CodeAnalysis;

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

    readonly JvmExceptionTableEntry[] _exceptionTable;
    readonly List<TryBlock> _blocks;

    /// <summary>
    /// The instructions at which another block becomes the innermost one, in the order of the code, and that block.
    /// </summary>
    readonly List<(int InstructionIndex, int Block)> _borders;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="exceptionTable"></param>
    /// <param name="blocks">The blocks by their number. A block comes before those in it.</param>
    /// <param name="borders">The instructions at which another block becomes the innermost one, in the order of the code, and that block.</param>
    public TryBlockTree(JvmExceptionTableEntry[] exceptionTable, List<TryBlock> blocks, List<(int InstructionIndex, int Block)> borders)
    {
        _exceptionTable = exceptionTable;
        _blocks = blocks;
        _borders = borders;
    }

    /// <summary>
    /// Gets the tree of a method without try blocks.
    /// </summary>
    public static TryBlockTree Empty { get; } = new([], [default], []);

    /// <summary>
    /// Gets the number of blocks with the method itself.
    /// </summary>
    public int Count => _blocks.Count;

    /// <summary>
    /// Gets a block.
    /// </summary>
    /// <param name="block"></param>
    /// <returns></returns>
    public TryBlock this[int block] => _blocks[block];

    /// <summary>
    /// Gets the entry of the exception table that a block comes from.
    /// </summary>
    /// <param name="block"></param>
    /// <returns></returns>
    public JvmExceptionTableEntry GetEntry(int block) => _exceptionTable[_blocks[block].Entry];

    /// <summary>
    /// Gets the number of the innermost block that an instruction is in.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public int GetBlock(int index)
    {
        // the last border that isn't after the instruction
        int low = 0, high = _borders.Count;
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (_borders[middle].InstructionIndex <= index)
                low = middle + 1;
            else
                high = middle;
        }

        return low == 0 ? Method : _borders[low - 1].Block;
    }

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
        while (!Contains(first, second))
            first = _blocks[first].Parent;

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
