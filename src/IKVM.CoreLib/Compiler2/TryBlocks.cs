using System;
using System.Collections.Generic;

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
static class TryBlocks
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

    /// <summary>
    /// Finds all branches of the instructions that can be executed.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <returns></returns>
    public static Branch[] FindBranches(JvmCode code, ReadOnlySpan<InstructionState> states)
    {
        var branches = new List<Branch>();
        for (var i = 0; i < code.Count; i++)
            if (states[i].IsReachable)
                foreach (var target in code.GetBranchTargets(i))
                    branches.Add(new(i, target));

        return branches.ToArray();
    }

    /// <summary>
    /// Creates the blocks.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="branches">All branches of the method.</param>
    /// <param name="faultHandlers">The handlers that become fault handlers, by their first instruction.</param>
    /// <returns></returns>
    /// <exception cref="BytecodeVerificationException">There would be too many of them.</exception>
    public static TryBlockTree Create(JvmCode code, ReadOnlySpan<InstructionState> states, ReadOnlySpan<Branch> branches, Dictionary<int, FaultHandler> faultHandlers)
    {
        var ranges = FindRanges(code, states, faultHandlers);

        // How many blocks can go on at an instruction although something branches there. The other blocks around it end before it and begin anew.
        // Splitting one block can make it necessary to split another one.
        var continuedBlockCounts = new Dictionary<int, int>();
        var tree = CreateTree(code, ranges, continuedBlockCounts);
        for (var i = 0; SplitBlocks(tree, branches, faultHandlers, continuedBlockCounts); i++)
        {
            if (i == MaxRounds)
                SplitAtAllTargets(code, branches, continuedBlockCounts);

            tree = CreateTree(code, ranges, continuedBlockCounts);
        }

        return tree;
    }

    #region Ranges

    /// <summary>
    /// Finds the ranges that the exception table protects.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="faultHandlers"></param>
    /// <returns>The ranges in the order in which they begin.</returns>
    static List<ProtectedRange> FindRanges(JvmCode code, ReadOnlySpan<InstructionState> states, Dictionary<int, FaultHandler> faultHandlers)
    {
        var ranges = new List<ProtectedRange>();
        var table = code.ExceptionTable;
        for (var i = 0; i < table.Length; i++)
        {
            var (first, start, end) = (i, table[i].Start, GetEnd(table[i], faultHandlers));
            while (i + 1 < table.Length && Continues(code, table[i + 1], table[first], end))
                end = GetEnd(table[++i], faultHandlers);

            // if the handler can't be reached, no instruction in the range can
            if (start < end && states[table[first].Handler].IsReachable)
                ranges.Add(new(start, end, first));
        }

        ranges.Sort();
        return ranges;
    }

    /// <summary>
    /// Gets where the instructions end that an entry covers. Java compilers let some fault handlers protect themselves, which means
    /// nothing.
    /// </summary>
    /// <param name="entry"></param>
    /// <param name="faultHandlers"></param>
    /// <returns></returns>
    static int GetEnd(in JvmExceptionTableEntry entry, Dictionary<int, FaultHandler> faultHandlers)
    {
        if (faultHandlers.TryGetValue(entry.Handler, out var faultHandler) && entry.Start < faultHandler.End && faultHandler.Handler < entry.End)
            return faultHandler.Handler;

        return entry.End;
    }

    /// <summary>
    /// Gets whether an entry only continues the one before it. Java compilers begin a new one after every return in a try block. If the
    /// instructions between them can't throw, a single block is enough.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="entry"></param>
    /// <param name="previous"></param>
    /// <param name="previousEnd"></param>
    /// <returns></returns>
    static bool Continues(JvmCode code, in JvmExceptionTableEntry entry, in JvmExceptionTableEntry previous, int previousEnd)
    {
        if (!entry.HasSameHandlerAs(previous) || entry.Start < previousEnd)
            return false;

        for (var i = previousEnd; i < entry.Start; i++)
            if (!code[i].LoadsLocal && !code[i].IsReturn && code[i].OpCode != ByteCode.OpCode.Goto)
                return false;

        return true;
    }

    #endregion

    #region Blocks

    /// <summary>
    /// Creates the blocks from the ranges.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="ranges"></param>
    /// <param name="continuedBlockCounts"></param>
    /// <returns></returns>
    static TryBlockTree CreateTree(JvmCode code, List<ProtectedRange> ranges, Dictionary<int, int> continuedBlockCounts)
    {
        var blocks = new List<TryBlock>() { default };      // the method itself
        var innermostBlocks = new int[code.Count + 1];

        // nothing changes anywhere else
        var positions = new SortedSet<int>(continuedBlockCounts.Keys);
        foreach (var range in ranges)
        {
            positions.Add(range.Start);
            positions.Add(range.End);
        }

        // all of them begin with the outermost one
        var active = new List<ProtectedRange>();
        var visible = new List<ProtectedRange>();
        var open = new List<int>();
        var handlers = new HashSet<(int Handler, int CatchType)>();

        var (next, start, block) = (0, 0, TryBlockTree.Method);
        foreach (var position in positions)
        {
            innermostBlocks.AsSpan(start, position - start).Fill(block);

            RemoveEnded(active, position);
            for (; next < ranges.Count && ranges[next].Start == position; next++)
                InsertByEntry(active, ranges[next]);

            // with a single range there is nothing to hide
            if (active.Count > 1)
                FindVisibleRanges(code, active, visible, handlers);

            var limit = continuedBlockCounts.TryGetValue(position, out var count) ? count : int.MaxValue;
            ReopenBlocks(code, blocks, open, position, active.Count > 1 ? visible : active, limit);
            (start, block) = (position, open.Count == 0 ? TryBlockTree.Method : open[open.Count - 1]);
        }

        return new(blocks.ToArray(), innermostBlocks);
    }

    /// <summary>
    /// Removes the ranges that end at a position or before it.
    /// </summary>
    /// <param name="active"></param>
    /// <param name="position"></param>
    static void RemoveEnded(List<ProtectedRange> active, int position)
    {
        for (var i = active.Count - 1; i >= 0; i--)
            if (active[i].End <= position)
                active.RemoveAt(i);
    }

    /// <summary>
    /// Finds the ranges whose handler can be executed. If several have the same handler, the JVM only comes to the first one.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="active">The ranges that cover an instruction. The one that comes last in the exception table is the first one.</param>
    /// <param name="visible">Receives the result, in the same order.</param>
    /// <param name="handlers">Is used to remember the handlers that have been found.</param>
    static void FindVisibleRanges(JvmCode code, List<ProtectedRange> active, List<ProtectedRange> visible, HashSet<(int Handler, int CatchType)> handlers)
    {
        visible.Clear();
        handlers.Clear();
        for (var i = active.Count - 1; i >= 0; i--)
        {
            ref readonly var entry = ref code.ExceptionTable[active[i].Entry];
            if (handlers.Add((entry.Handler, entry.CatchType)))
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
    /// <param name="code"></param>
    /// <param name="blocks">All blocks so far. Receives the new ones.</param>
    /// <param name="open">The blocks around the instruction before. Receives those around this one.</param>
    /// <param name="position"></param>
    /// <param name="ranges">The ranges that cover the instruction, beginning with the outermost one.</param>
    /// <param name="limit">How many blocks can go on at most.</param>
    static void ReopenBlocks(JvmCode code, List<TryBlock> blocks, List<int> open, int position, List<ProtectedRange> ranges, int limit)
    {
        // the outer blocks go on as long as they belong to the same entries and nothing branches into their middle here
        var continued = 0;
        while (continued < open.Count && continued < ranges.Count && continued < limit && blocks[open[continued]].Entry == ranges[continued].Entry)
            continued++;

        for (var i = continued; i < open.Count; i++)
            blocks[open[i]] = blocks[open[i]] with { End = position };

        // every other range gets a new block
        open.RemoveRange(continued, open.Count - continued);
        for (var i = continued; i < ranges.Count; i++)
        {
            if (blocks.Count > MaxBlockCount)
                throw new BytecodeVerificationException(code[position].Offset, "Too many overlapping entries in the exception table");

            ref readonly var entry = ref code.ExceptionTable[ranges[i].Entry];
            blocks.Add(new(i == 0 ? TryBlockTree.Method : open[i - 1], ranges[i].Entry, entry.Handler, entry.CatchType, Start: position, End: position, Depth: i + 1));
            open.Add(blocks.Count - 1);
        }
    }

    #endregion

    #region Splitting

    /// <summary>
    /// Lets all blocks begin anew at every instruction that something branches to. That is more than necessary, but then nothing can branch into
    /// the middle of a block any more.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="branches"></param>
    /// <param name="continuedBlockCounts"></param>
    static void SplitAtAllTargets(JvmCode code, ReadOnlySpan<Branch> branches, Dictionary<int, int> continuedBlockCounts)
    {
        foreach (var branch in branches)
            continuedBlockCounts[branch.Target] = 0;

        foreach (var entry in code.ExceptionTable)
            continuedBlockCounts[entry.Handler] = 0;
    }

    /// <summary>
    /// Finds the instructions at which blocks have to end and begin anew, because something branches into their middle.
    /// </summary>
    /// <param name="tree"></param>
    /// <param name="branches"></param>
    /// <param name="faultHandlers"></param>
    /// <param name="continuedBlockCounts">Receives how many blocks can go on at each of them.</param>
    /// <returns>Whether there is one that wasn't known before.</returns>
    static bool SplitBlocks(TryBlockTree tree, ReadOnlySpan<Branch> branches, Dictionary<int, FaultHandler> faultHandlers, Dictionary<int, int> continuedBlockCounts)
    {
        var isSplit = false;
        foreach (var branch in branches)
            isSplit |= SplitBlocksAround(tree, branch.Target, tree.GetBlock(branch.Source), continuedBlockCounts);

        // a catch block stands in the block around the try block, and leads to the handler from there
        for (var i = 1; i < tree.Count; i++)
            if (!faultHandlers.ContainsKey(tree[i].Handler))
                isSplit |= SplitBlocksAround(tree, tree[i].Handler, tree[i].Parent, continuedBlockCounts);

        return isSplit;
    }

    /// <summary>
    /// Lets the blocks around an instruction begin anew there if it is in their middle and a branch from outside of them leads to it.
    /// </summary>
    /// <param name="tree"></param>
    /// <param name="target">The index of the instruction.</param>
    /// <param name="sourceBlock">The number of the block that the branch comes from.</param>
    /// <param name="continuedBlockCounts"></param>
    /// <returns>Whether they didn't do that before.</returns>
    static bool SplitBlocksAround(TryBlockTree tree, int target, int sourceBlock, Dictionary<int, int> continuedBlockCounts)
    {
        // the branch enters all blocks around its target up to one that also contains its source. Those that begin with the target can be entered
        var isInMiddle = false;
        var commonBlock = tree.GetBlock(target);
        for (; !tree.Contains(commonBlock, sourceBlock); commonBlock = tree[commonBlock].Parent)
            isInMiddle |= tree[commonBlock].Start != target;

        var continuedCount = tree[commonBlock].Depth;
        if (!isInMiddle || continuedBlockCounts.TryGetValue(target, out var known) && known <= continuedCount)
            return false;

        continuedBlockCounts[target] = continuedCount;
        return true;
    }

    #endregion

}
