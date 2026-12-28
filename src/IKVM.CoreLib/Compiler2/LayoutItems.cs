using System;
using System.Collections.Generic;

using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Puts the instructions of a method with exception handlers into the order in which they are written, with the borders of its try blocks.
/// </summary>
ref struct LayoutItems
{

    /// <summary>
    /// How many instructions may be written for each one of the Java code, if there are fault handlers in fault handlers. Their copies
    /// multiply.
    /// </summary>
    const int MaxCopies = 8;

    /// <summary>
    /// How many instructions may be written in addition, so that small methods never reach the limit.
    /// </summary>
    const int SpareInstructions = 4000;

    /// <summary>
    /// How many fault handlers may be nested. <see cref="TryAdd"/> calls itself for each of them.
    /// </summary>
    const int MaxNestedHandlers = 100;

    readonly JvmCode _code;
    readonly ReadOnlySpan<InstructionState> _states;
    readonly TryBlockTree _blocks;
    readonly Dictionary<int, FaultHandler> _faultHandlers;
    readonly HashSet<int> _synchronizedBlocks;
    readonly List<LayoutItem> _items;
    int _instructionCount;
    int _nestedHandlerCount;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="blocks"></param>
    /// <param name="faultHandlers">The fault handlers by their first instruction.</param>
    /// <param name="synchronizedBlocks">The numbers of the blocks that get a finally handler.</param>
    LayoutItems(JvmCode code, ReadOnlySpan<InstructionState> states, TryBlockTree blocks, Dictionary<int, FaultHandler> faultHandlers, HashSet<int> synchronizedBlocks)
    {
        _code = code;
        _states = states;
        _blocks = blocks;
        _faultHandlers = faultHandlers;
        _synchronizedBlocks = synchronizedBlocks;
        _items = [];
        _instructionCount = 0;
        _nestedHandlerCount = 0;
    }

    /// <summary>
    /// Creates the items for a method.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="blocks"></param>
    /// <param name="faultHandlers">The fault handlers by their first instruction.</param>
    /// <param name="removedReleases">Receives the loads of the locks that finally handlers release.</param>
    /// <returns><c>null</c> if the copies of the fault handlers have become too many.</returns>
    public static LayoutItem[]? TryCreate(JvmCode code, ReadOnlySpan<InstructionState> states, TryBlockTree blocks, Dictionary<int, FaultHandler> faultHandlers, HashSet<int> removedReleases)
    {
        var synchronizedBlocks = SynchronizedBlocks.Find(code, states, blocks, faultHandlers, removedReleases);
        var items = new LayoutItems(code, states, blocks, faultHandlers, synchronizedBlocks);
        return items.TryAdd(0, code.Count, TryBlockTree.Method) ? items._items.ToArray() : null;
    }

    /// <summary>
    /// Adds the instructions from one index up to another, with the try blocks in them.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="end"></param>
    /// <param name="outerBlock">The try block that both ends are in.</param>
    /// <param name="currentHandler">The fault handler that the instructions belong to, if they are the copy of one.</param>
    /// <returns>Whether there weren't too many instructions.</returns>
    bool TryAdd(int start, int end, int outerBlock, FaultHandler? currentHandler = null)
    {
        var block = outerBlock;
        for (var i = start; i < end;)
        {
            if (!_states[i].IsReachable)
            {
                i++;
                continue;
            }

            // the blocks that don't contain the instruction end before it
            var target = _blocks.GetBlock(i);
            if (!TryEndTryBlocks(ref block, _blocks.GetCommonBlock(block, target)))
                return false;

            // a fault handler is left out at its own place, because only the copies are executed
            if (_faultHandlers.TryGetValue(i, out var handler) && handler != currentHandler)
            {
                i = handler.End;
                continue;
            }

            for (var depth = _blocks[block].Depth; depth < _blocks[target].Depth; depth++)
                _items.Add(new(LayoutItemKind.TryBegin, i));

            block = target;
            if (currentHandler != null && currentHandler.RethrowsAt(_code, i))
            {
                _items.Add(new(LayoutItemKind.FaultExit, i));
                i += currentHandler.RethrowLength;
                continue;
            }

            var rangeEnd = FindRangeEnd(i, end, block, currentHandler);
            _items.Add(new(LayoutItemKind.Instructions, i, rangeEnd));
            _instructionCount += rangeEnd - i;
            i = rangeEnd;
        }

        return TryEndTryBlocks(ref block, outerBlock) && !IsTooMuch;
    }

    /// <summary>
    /// Finds the end of the instructions that can be written one after the other. No try block and no fault handler begins or ends among them.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="end">The index after the last instruction that can belong to them.</param>
    /// <param name="block">The innermost block that the first instruction is in.</param>
    /// <param name="currentHandler">The fault handler that the instructions belong to, if they are the copy of one.</param>
    /// <returns></returns>
    readonly int FindRangeEnd(int start, int end, int block, FaultHandler? currentHandler)
    {
        for (var i = start + 1; i < end; i++)
            if (_blocks.GetBlock(i) != block || _faultHandlers.ContainsKey(i) || currentHandler != null && currentHandler.RethrowsAt(_code, i))
                return i;

        return end;
    }

    /// <summary>
    /// Ends try blocks with their handlers, beginning with the innermost one.
    /// </summary>
    /// <param name="block">The innermost block. Receives the one that is still open afterwards.</param>
    /// <param name="outerBlock">The block that doesn't end.</param>
    /// <returns>Whether there weren't too many instructions.</returns>
    bool TryEndTryBlocks(ref int block, int outerBlock)
    {
        for (; block != outerBlock; block = _blocks[block].Parent)
        {
            if (!_faultHandlers.TryGetValue(_blocks[block].Handler, out var handler))
            {
                _items.Add(new(LayoutItemKind.Catch, _blocks[block].Handler, CatchType: _blocks[block].CatchType));
                _items.Add(new(LayoutItemKind.TryEnd));
                continue;
            }

            _items.Add(new(_synchronizedBlocks.Contains(block) ? LayoutItemKind.FinallyBegin : LayoutItemKind.FaultBegin, handler.Start, handler.End));

            _nestedHandlerCount++;
            if (IsTooMuch || !TryAdd(handler.Start, handler.End, _blocks.GetBlock(handler.Handler), handler))
                return false;

            _nestedHandlerCount--;
            _items.Add(new(LayoutItemKind.TryEnd));
        }

        return true;
    }

    /// <summary>
    /// Gets whether the copies of fault handlers have become too many.
    /// </summary>
    readonly bool IsTooMuch => _instructionCount > MaxCopies * _code.Count + SpareInstructions || _nestedHandlerCount > MaxNestedHandlers;

}
