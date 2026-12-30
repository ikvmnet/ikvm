using System;
using System.Collections.Generic;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Collections;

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
    /// How often <see cref="AddSplits"/> may find something. No Java compiler writes code that needs more, but a class file could be made so that it
    /// takes forever.
    /// </summary>
    const int MaxRounds = 10;

    /// <summary>
    /// The highest number of blocks. No Java compiler writes a method that needs nearly as many, and .NET takes very long to create a method
    /// with more.
    /// </summary>
    const int MaxBlockCount = 1 << 15;

    /// <summary>
    /// The number of instructions below which working memory is allocated with stackalloc.
    /// </summary>
    const int StackallocThreshold = 256;

    /// <summary>
    /// The depth that stands for no split: every block can go on at the instruction.
    /// </summary>
    const int NoSplit = int.MaxValue;

    /// <summary>
    /// Finds all branches of the instructions that can be executed.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="branches">Is used for the result. Its previous content is discarded.</param>
    /// <returns></returns>
    public static ReadOnlySpan<Branch> FindBranches(JvmCode code, ReadOnlySpan<InstructionState> states, ArrayBuilder<Branch> branches)
    {
        branches.Clear();
        for (var i = 0; i < code.Count; i++)
            if (states[i].IsReachable)
                foreach (var target in code.GetBranchTargets(i))
                    branches.Add(new(i, target));

        return branches.AsSpan();
    }

    /// <summary>
    /// Creates the blocks.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="branches">All branches of the method.</param>
    /// <param name="faultHandlers">The handlers that become fault handlers, by their first instruction.</param>
    /// <param name="buffers"></param>
    /// <returns></returns>
    /// <exception cref="BytecodeVerificationException">There would be too many of them.</exception>
    public static TryBlockTree Create(JvmCode code, ReadOnlySpan<InstructionState> states, ReadOnlySpan<Branch> branches, Dictionary<int, FaultHandler> faultHandlers, LayoutBuffers buffers)
    {
        var ranges = FindRanges(code, states, faultHandlers, buffers.Ranges);

        // For each instruction the depth of the innermost block that can go on there. The blocks inside of that one end before the instruction and begin
        // anew, because something branches there from outside of them. Splitting one block can make it necessary to split another one.
        Span<int> splits = code.Count < StackallocThreshold ? stackalloc int[StackallocThreshold] : new int[code.Count + 1];
        splits.Fill(NoSplit);

        var rounds = 0;
        TryBlockTree tree;
        do
        {
            if (rounds++ > MaxRounds)
                SplitAtAllTargets(code, branches, splits);

            tree = CreateTree(code, ranges, splits, buffers);
        }
        while (AddSplits(tree, branches, faultHandlers, splits));

        return tree;
    }

    #region Ranges

    /// <summary>
    /// Finds the ranges that the exception table protects.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="faultHandlers"></param>
    /// <param name="ranges">Is used for the result. Its previous content is discarded.</param>
    /// <returns>The ranges in the order in which they begin.</returns>
    static ReadOnlySpan<ProtectedRange> FindRanges(JvmCode code, ReadOnlySpan<InstructionState> states, Dictionary<int, FaultHandler> faultHandlers, ArrayBuilder<ProtectedRange> ranges)
    {
        ranges.Clear();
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
        return ranges.AsSpan();
    }

    /// <summary>
    /// Gets where the instructions end that an entry covers. Java compilers let some fault handlers protect themselves, which means
    /// nothing.
    /// </summary>
    /// <remarks>
    /// For any other handler it means something, even if the only instruction is the store of the exception, which can't throw. If a thread of .NET Framework
    /// is aborted while it is in the catch handler, the abort is raised there.
    /// </remarks>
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
            if (!code[i].LoadsLocal && !code[i].IsReturn && code[i].OpCode != OpCode.Goto)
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
    /// <param name="splits">For each instruction the depth of the innermost block that can go on there.</param>
    /// <param name="buffers"></param>
    /// <returns></returns>
    static TryBlockTree CreateTree(JvmCode code, ReadOnlySpan<ProtectedRange> ranges, ReadOnlySpan<int> splits, LayoutBuffers buffers)
    {
        // the ranges that cover an instruction only change where one begins or ends
        Span<bool> isBorder = code.Count < StackallocThreshold ? stackalloc bool[StackallocThreshold] : new bool[code.Count + 1];
        foreach (ref readonly var range in ranges)
            isBorder[range.Start] = isBorder[range.End] = true;

        // the ranges that cover an instruction, and the numbers of the blocks around it, each beginning with the outermost one
        var (active, open) = (buffers.ActiveRanges, buffers.OpenBlocks);
        active.Clear();
        open.Clear();

        var blocks = buffers.Blocks;
        blocks.Clear();
        blocks.Add(default);        // the method itself

        var innermostBlocks = new int[code.Count + 1];
        var next = 0;
        for (var i = 0; i < innermostBlocks.Length; i++)
        {
            if (isBorder[i])
            {
                RemoveEnded(active, i);
                for (; next < ranges.Length && ranges[next].Start == i; next++)
                    InsertByEntry(active, ranges[next]);
            }

            // with a single range there is nothing to hide
            if (isBorder[i] || splits[i] != NoSplit)
                ReopenBlocks(code, i, active.Count > 1 ? FindVisibleRanges(code, active.AsSpan(), buffers) : active.AsSpan(), splits[i], blocks, open);

            innermostBlocks[i] = open.Count == 0 ? TryBlockTree.Method : open[open.Count - 1];
        }

        return new(blocks.ToArray(), innermostBlocks);
    }

    /// <summary>
    /// Removes the ranges that don't cover an instruction any more.
    /// </summary>
    /// <param name="active"></param>
    /// <param name="index"></param>
    static void RemoveEnded(ArrayBuilder<ProtectedRange> active, int index)
    {
        var count = 0;
        foreach (var range in active.AsSpan())
            if (range.End > index)
                active[count++] = range;

        active.RemoveLast(active.Count - count);
    }

    /// <summary>
    /// Inserts a range among those that cover the same instruction. The entry that comes first in the exception table is the innermost.
    /// </summary>
    /// <param name="active"></param>
    /// <param name="range"></param>
    static void InsertByEntry(ArrayBuilder<ProtectedRange> active, in ProtectedRange range)
    {
        active.Add(range);
        for (var i = active.Count - 1; i > 0 && active[i - 1].Entry < active[i].Entry; i--)
            (active[i - 1], active[i]) = (active[i], active[i - 1]);
    }

    /// <summary>
    /// Finds the ranges whose handler can be executed. If several have the same handler, the JVM only comes to the first one.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="active">The ranges that cover an instruction. The one that comes last in the exception table is the first one.</param>
    /// <param name="buffers"></param>
    /// <returns>These ranges in the same order.</returns>
    static ReadOnlySpan<ProtectedRange> FindVisibleRanges(JvmCode code, ReadOnlySpan<ProtectedRange> active, LayoutBuffers buffers)
    {
        var (visible, handlers) = (buffers.VisibleRanges, buffers.VisibleHandlers);
        visible.Clear();
        handlers.Clear();
        for (var i = active.Length - 1; i >= 0; i--)
        {
            ref readonly var entry = ref code.ExceptionTable[active[i].Entry];
            if (handlers.Add((entry.Handler, entry.CatchType)))
                visible.Add(active[i]);
        }

        visible.AsSpan().Reverse();
        return visible.AsSpan();
    }

    /// <summary>
    /// Ends the blocks that don't go on at an instruction, and begins a block for each range that has none.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="index"></param>
    /// <param name="ranges">The ranges that cover the instruction, beginning with the outermost one.</param>
    /// <param name="maxDepth">The depth of the innermost block that can go on.</param>
    /// <param name="blocks">All blocks so far. Receives the new ones.</param>
    /// <param name="open">The blocks around the instruction before. Receives those around this one.</param>
    static void ReopenBlocks(JvmCode code, int index, ReadOnlySpan<ProtectedRange> ranges, int maxDepth, ArrayBuilder<TryBlock> blocks, ArrayBuilder<int> open)
    {
        // the outer blocks go on as long as they belong to the same entries and nothing branches into their middle here
        var depth = 0;
        while (depth < open.Count && depth < ranges.Length && depth < maxDepth && blocks[open[depth]].Entry == ranges[depth].Entry)
            depth++;

        for (var i = depth; i < open.Count; i++)
            blocks[open[i]] = blocks[open[i]] with { End = index };

        // every other range gets a new block
        open.RemoveLast(open.Count - depth);
        for (var i = depth; i < ranges.Length; i++)
        {
            if (blocks.Count > MaxBlockCount)
                throw new BytecodeVerificationException(code[index].Offset, "Too many overlapping entries in the exception table");

            ref readonly var entry = ref code.ExceptionTable[ranges[i].Entry];
            blocks.Add(new(i == 0 ? TryBlockTree.Method : open[i - 1], ranges[i].Entry, entry.Handler, entry.CatchType, Start: index, End: index, Depth: i + 1));
            open.Add(blocks.Count - 1);
        }
    }

    #endregion

    #region Splits

    /// <summary>
    /// Lets all blocks begin anew at every instruction that something branches to. That is more than necessary, but then nothing can branch into
    /// the middle of a block any more.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="branches"></param>
    /// <param name="splits"></param>
    static void SplitAtAllTargets(JvmCode code, ReadOnlySpan<Branch> branches, Span<int> splits)
    {
        foreach (ref readonly var branch in branches)
            splits[branch.Target] = 0;

        foreach (ref readonly var entry in code.ExceptionTable)
            splits[entry.Handler] = 0;
    }

    /// <summary>
    /// Finds the instructions at which blocks have to end and begin anew, because something branches into their middle.
    /// </summary>
    /// <param name="tree"></param>
    /// <param name="branches"></param>
    /// <param name="faultHandlers"></param>
    /// <param name="splits">Receives for each of them the depth of the innermost block that can go on there.</param>
    /// <returns>Whether there is one that wasn't known before.</returns>
    static bool AddSplits(TryBlockTree tree, ReadOnlySpan<Branch> branches, Dictionary<int, FaultHandler> faultHandlers, Span<int> splits)
    {
        var isAdded = false;
        foreach (ref readonly var branch in branches)
            isAdded |= AddSplit(tree, branch.Target, tree.GetBlock(branch.Source), splits);

        // a catch block stands in the block around the try block, and leads to the handler from there
        for (var i = 1; i < tree.Count; i++)
            if (!faultHandlers.ContainsKey(tree[i].Handler))
                isAdded |= AddSplit(tree, tree[i].Handler, tree[i].Parent, splits);

        return isAdded;
    }

    /// <summary>
    /// Lets the blocks around an instruction begin anew there if it is in their middle and a branch from outside of them leads to it.
    /// </summary>
    /// <param name="tree"></param>
    /// <param name="target">The index of the instruction.</param>
    /// <param name="sourceBlock">The number of the block that the branch comes from.</param>
    /// <param name="splits"></param>
    /// <returns>Whether they didn't do that before.</returns>
    static bool AddSplit(TryBlockTree tree, int target, int sourceBlock, Span<int> splits)
    {
        // the branch enters all blocks around its target up to one that also contains its source. Those that begin with the target can be entered
        var isInMiddle = false;
        var targetBlock = tree.GetBlock(target);
        var commonBlock = tree.GetCommonBlock(targetBlock, sourceBlock);
        for (var block = targetBlock; block != commonBlock; block = tree[block].Parent)
            isInMiddle |= tree[block].Start != target;

        var depth = tree[commonBlock].Depth;
        if (!isInMiddle || splits[target] <= depth)
            return false;

        splits[target] = depth;
        return true;
    }

    #endregion

}
