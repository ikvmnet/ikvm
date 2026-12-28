using System;
using System.Collections.Generic;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Turns the exception table into try blocks that .NET accepts.
/// </summary>
/// <remarks>
/// <para>
/// The JVM looks for the first entry of the table that covers the instruction, and an entry can cover anything. The blocks of .NET are nested,
/// and code can only get into them through their first instruction (ECMA-335 I.12.4.2). So an entry becomes several blocks side by side if it
/// overlaps with another one or if something branches into its middle. Their handlers are the same, so it makes no difference.
/// </para>
/// <para>
/// If many entries overlap, this makes many times more blocks than there are entries. No Java compiler writes such a table.
/// </para>
/// </remarks>
sealed class TryBlockBuilder
{

    /// <summary>
    /// The instructions that one or more entries of the exception table cover, which have the same handler.
    /// </summary>
    /// <param name="Start"></param>
    /// <param name="End"></param>
    /// <param name="Entry">The index of the first of these entries.</param>
    readonly record struct ProtectedRange(int Start, int End, int Entry) : IComparable<ProtectedRange>
    {

        /// <inheritdoc />
        public int CompareTo(ProtectedRange other) => (Start, End, Entry).CompareTo((other.Start, other.End, other.Entry));

    }

    /// <summary>
    /// How often <see cref="SplitBlocks"/> may find something. No Java compiler writes code that needs more, but a class file could be made so
    /// that it takes forever.
    /// </summary>
    const int MaxRounds = 10;

    /// <summary>
    /// The highest number of blocks. No Java compiler writes a method that needs nearly as many, and .NET takes very long to create a method
    /// with more.
    /// </summary>
    const int MaxBlockCount = 1 << 15;

    readonly MethodAnalysis _analysis;
    readonly JvmCode _code;
    readonly List<Branch> _branches;
    readonly Dictionary<int, FaultHandler> _faultHandlers;
    readonly List<ProtectedRange> _ranges = [];

    /// <summary>
    /// How many blocks can go on at an instruction although something branches there. The other blocks around it end before it and begin anew.
    /// </summary>
    readonly Dictionary<int, int> _continuedBlockCounts = [];

    /// <summary>
    /// The blocks by their number.
    /// </summary>
    List<TryBlock> _blocks = [];

    /// <summary>
    /// The instructions at which another block becomes the innermost one, in the order of the code, and that block.
    /// </summary>
    List<(int InstructionIndex, int Block)> _borders = [];

    /// <summary>
    /// The handlers that <see cref="FindVisibleRanges"/> has already found, with the class of exceptions that they catch.
    /// </summary>
    HashSet<(int Handler, int CatchType)>? _handlers;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="branches">All branches of the method.</param>
    /// <param name="faultHandlers">The handlers that become fault handlers, by their first instruction.</param>
    public TryBlockBuilder(MethodAnalysis analysis, List<Branch> branches, Dictionary<int, FaultHandler> faultHandlers)
    {
        _analysis = analysis;
        _code = analysis.Code;
        _branches = branches;
        _faultHandlers = faultHandlers;
    }

    /// <summary>
    /// Creates the blocks.
    /// </summary>
    /// <returns></returns>
    /// <exception cref="BytecodeVerificationException">There would be too many of them.</exception>
    public TryBlockTree Build()
    {
        FindRanges();

        // splitting one block can make it necessary to split another one
        var tree = CreateTree();
        for (var i = 0; SplitBlocks(tree); i++)
        {
            if (i == MaxRounds)
                SplitAtAllTargets();

            tree = CreateTree();
        }

        return tree;
    }

    #region Ranges

    /// <summary>
    /// Finds the ranges that the exception table protects.
    /// </summary>
    void FindRanges()
    {
        var table = _code.ExceptionTable;
        for (var i = 0; i < table.Length; i++)
        {
            var (first, start, end) = (i, table[i].Start, GetEnd(table[i]));
            while (i + 1 < table.Length && Continues(table[i + 1], table[first], end))
                end = GetEnd(table[++i]);

            // if the handler can't be reached, no instruction in the range can
            if (start < end && _analysis[table[first].Handler].IsReachable)
                _ranges.Add(new(start, end, first));
        }

        _ranges.Sort();
    }

    /// <summary>
    /// Gets where the instructions end that an entry covers. Java compilers let some fault handlers protect themselves, which means
    /// nothing.
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    int GetEnd(in JvmExceptionTableEntry entry)
    {
        if (_faultHandlers.TryGetValue(entry.Handler, out var faultHandler) && entry.Start < faultHandler.End && faultHandler.Handler < entry.End)
            return faultHandler.Handler;

        return entry.End;
    }

    /// <summary>
    /// Gets whether an entry only continues the one before it. Java compilers begin a new one after every return in a try block. If the
    /// instructions between them can't throw, a single block is enough.
    /// </summary>
    /// <param name="entry"></param>
    /// <param name="previous"></param>
    /// <param name="previousEnd"></param>
    /// <returns></returns>
    bool Continues(in JvmExceptionTableEntry entry, in JvmExceptionTableEntry previous, int previousEnd)
    {
        if (!entry.HasSameHandlerAs(previous) || entry.Start < previousEnd)
            return false;

        for (var i = previousEnd; i < entry.Start; i++)
            if (!_code[i].LoadsLocal && !_code[i].IsReturn && _code[i].OpCode != OpCode.Goto)
                return false;

        return true;
    }

    #endregion

    #region Blocks

    /// <summary>
    /// Creates the blocks from the ranges.
    /// </summary>
    /// <returns></returns>
    TryBlockTree CreateTree()
    {
        _blocks = [default];        // the method itself
        _borders = [];

        // nothing changes anywhere else
        var positions = new SortedSet<int>(_continuedBlockCounts.Keys);
        foreach (var range in _ranges)
        {
            positions.Add(range.Start);
            positions.Add(range.End);
        }

        // all of them begin with the outermost one
        var active = new List<ProtectedRange>();
        var visible = new List<ProtectedRange>();
        var open = new List<int>();
        var next = 0;
        foreach (var position in positions)
        {
            active.RemoveAll(range => range.End <= position);
            for (; next < _ranges.Count && _ranges[next].Start == position; next++)
                InsertByEntry(active, _ranges[next]);

            // with a single range there is nothing to hide
            if (active.Count > 1)
                FindVisibleRanges(active, visible);

            ReopenBlocks(position, active.Count > 1 ? visible : active, open);
        }

        return new(_code.ExceptionTable.ToArray(), _blocks, _borders);
    }

    /// <summary>
    /// Finds the ranges whose handler can be executed. If several have the same handler, the JVM only comes to the first one.
    /// </summary>
    /// <param name="active">The ranges that cover an instruction. The one that comes last in the exception table is the first one.</param>
    /// <param name="visible">Receives the result, in the same order.</param>
    void FindVisibleRanges(List<ProtectedRange> active, List<ProtectedRange> visible)
    {
        visible.Clear();
        (_handlers ??= []).Clear();
        for (var i = active.Count - 1; i >= 0; i--)
        {
            ref readonly var entry = ref _code.ExceptionTable[active[i].Entry];
            if (_handlers.Add((entry.Handler, entry.CatchType)))
                visible.Add(active[i]);
        }

        visible.Reverse();
    }

    /// <summary>
    /// Inserts a range among those that cover the same instruction. The entry that comes first in the exception table is the innermost.
    /// </summary>
    /// <param name="active"></param>
    /// <param name="range"></param>
    static void InsertByEntry(List<ProtectedRange> active, ProtectedRange range)
    {
        var index = active.Count;
        while (index > 0 && active[index - 1].Entry < range.Entry)
            index--;

        active.Insert(index, range);
    }

    /// <summary>
    /// Ends the blocks that don't go on at a position, and begins a block for each range that has none.
    /// </summary>
    /// <param name="position"></param>
    /// <param name="ranges">The ranges that cover the instruction, beginning with the outermost one.</param>
    /// <param name="open">The blocks around the instruction before. Receives those around this one.</param>
    void ReopenBlocks(int position, List<ProtectedRange> ranges, List<int> open)
    {
        // the outer blocks go on as long as they belong to the same entries and nothing branches into their middle here
        var limit = _continuedBlockCounts.TryGetValue(position, out var count) ? count : int.MaxValue;
        var continued = 0;
        while (continued < open.Count && continued < ranges.Count && continued < limit && _blocks[open[continued]].Entry == ranges[continued].Entry)
            continued++;

        for (var i = continued; i < open.Count; i++)
            _blocks[open[i]] = _blocks[open[i]] with { End = position };

        // every other range gets a new block
        open.RemoveRange(continued, open.Count - continued);
        for (var i = continued; i < ranges.Count; i++)
        {
            if (_blocks.Count > MaxBlockCount)
                throw new BytecodeVerificationException(_code[position].Offset, "Too many overlapping entries in the exception table");

            _blocks.Add(new(i == 0 ? TryBlockTree.Method : open[i - 1], ranges[i].Entry, position, position, i + 1));
            open.Add(_blocks.Count - 1);
        }

        var block = open.Count == 0 ? TryBlockTree.Method : open[open.Count - 1];
        var previousBlock = _borders.Count == 0 ? TryBlockTree.Method : _borders[_borders.Count - 1].Block;
        if (block != previousBlock)
            _borders.Add((position, block));
    }

    /// <summary>
    /// Lets all blocks begin anew at every instruction that something branches to. That is more than necessary, but then nothing can branch into
    /// the middle of a block any more.
    /// </summary>
    void SplitAtAllTargets()
    {
        foreach (var branch in _branches)
            _continuedBlockCounts[branch.Target] = 0;

        foreach (var entry in _code.ExceptionTable)
            _continuedBlockCounts[entry.Handler] = 0;
    }

    /// <summary>
    /// Finds the instructions at which blocks have to end and begin anew, because something branches into their middle.
    /// </summary>
    /// <param name="tree"></param>
    /// <returns>Whether there is one that wasn't known before.</returns>
    bool SplitBlocks(TryBlockTree tree)
    {
        var isSplit = false;
        foreach (var branch in _branches)
            isSplit |= SplitBlocksAround(tree, branch.Target, tree.GetBlock(branch.Source));

        // a catch block stands in the block around the try block, and leads to the handler from there
        for (var i = 1; i < tree.Count; i++)
            if (!_faultHandlers.ContainsKey(tree.GetEntry(i).Handler))
                isSplit |= SplitBlocksAround(tree, tree.GetEntry(i).Handler, tree[i].Parent);

        return isSplit;
    }

    /// <summary>
    /// Lets the blocks around an instruction begin anew there if it is in their middle and a branch from outside of them leads to it.
    /// </summary>
    /// <param name="tree"></param>
    /// <param name="target">The index of the instruction.</param>
    /// <param name="sourceBlock">The number of the block that the branch comes from.</param>
    /// <returns>Whether they didn't do that before.</returns>
    bool SplitBlocksAround(TryBlockTree tree, int target, int sourceBlock)
    {
        // the branch enters all blocks around its target up to one that also contains its source. Those that begin with the target can be entered
        var isInMiddle = false;
        var commonBlock = tree.GetBlock(target);
        for (; !tree.Contains(commonBlock, sourceBlock); commonBlock = tree[commonBlock].Parent)
            isInMiddle |= tree[commonBlock].Start != target;

        var continuedCount = tree[commonBlock].Depth;
        if (!isInMiddle || _continuedBlockCounts.TryGetValue(target, out var known) && known <= continuedCount)
            return false;

        _continuedBlockCounts[target] = continuedCount;
        return true;
    }

    #endregion

}
