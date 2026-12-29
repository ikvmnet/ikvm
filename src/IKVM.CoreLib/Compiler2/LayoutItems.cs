using System;
using System.Collections.Generic;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Puts the instructions of a method with exception handlers into the order in which they are written, with the borders of its try blocks.
/// </summary>
ref struct LayoutItems
{

    /// <summary>
    /// How many instructions may be written for each one of the Java code, if there are fault handlers in fault handlers. Their copies
    /// multiply. The same limit is there for the borders of the try blocks.
    /// </summary>
    const int MaxCopies = 8;

    /// <summary>
    /// How many instructions may be written in addition, so that small methods never reach the limit.
    /// </summary>
    const int SpareInstructions = 4000;

    /// <summary>
    /// How many fault handlers may be nested. <see cref="AddInstructions"/> calls itself for each of them.
    /// </summary>
    const int MaxNestedHandlers = 100;

    readonly JvmCode _code;
    readonly ReadOnlySpan<InstructionState> _states;
    readonly TryBlockTree _blocks;
    readonly Dictionary<int, FaultHandler> _faultHandlers;
    readonly ReadOnlySpan<bool> _synchronizedBlocks;
    readonly ArrayBuilder<LayoutItem> _items;
    int _instructionCount;
    int _nestedHandlerCount;

    /// <summary>
    /// Whether the copies of the fault handlers have become too many. Then nothing is added any more.
    /// </summary>
    bool _hasTooManyCopies;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="blocks"></param>
    /// <param name="faultHandlers">The fault handlers by their first instruction.</param>
    /// <param name="synchronizedBlocks">For each block whether it gets a finally handler. It is empty if none does.</param>
    /// <param name="items">Collects the items. Its previous content is discarded.</param>
    LayoutItems(JvmCode code, ReadOnlySpan<InstructionState> states, TryBlockTree blocks, Dictionary<int, FaultHandler> faultHandlers, ReadOnlySpan<bool> synchronizedBlocks, ArrayBuilder<LayoutItem> items)
    {
        _code = code;
        _states = states;
        _blocks = blocks;
        _faultHandlers = faultHandlers;
        _synchronizedBlocks = synchronizedBlocks;
        _items = items;
        _items.Clear();
        _instructionCount = 0;
        _nestedHandlerCount = 0;
        _hasTooManyCopies = false;
    }

    /// <summary>
    /// Creates the items for a method.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="blocks"></param>
    /// <param name="faultHandlers">The fault handlers by their first instruction.</param>
    /// <param name="synchronizedBlocks">For each block whether it gets a finally handler. It is empty if none does.</param>
    /// <param name="buffer">Is used for the items. Its previous content is discarded.</param>
    /// <returns><c>null</c> if the copies of the fault handlers have become too many.</returns>
    public static LayoutItem[]? TryCreate(JvmCode code, ReadOnlySpan<InstructionState> states, TryBlockTree blocks, Dictionary<int, FaultHandler> faultHandlers, ReadOnlySpan<bool> synchronizedBlocks, ArrayBuilder<LayoutItem> buffer)
    {
        var items = new LayoutItems(code, states, blocks, faultHandlers, synchronizedBlocks, buffer);
        items.AddInstructions(0, code.Count, TryBlockTree.Method);
        return items._hasTooManyCopies ? null : buffer.ToArray();
    }

    /// <summary>
    /// Adds the instructions from one index up to another, with the try blocks in them.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="end"></param>
    /// <param name="outerBlock">The try block that both ends are in.</param>
    /// <param name="currentHandler">The fault handler that the instructions belong to, if they are the copy of one.</param>
    void AddInstructions(int start, int end, int outerBlock, FaultHandler? currentHandler = null)
    {
        var block = outerBlock;
        for (var i = start; i < end && !_hasTooManyCopies;)
        {
            if (!_states[i].IsReachable)
            {
                i++;
                continue;
            }

            // the blocks that don't contain the instruction end before it
            var target = _blocks.GetBlock(i);
            EndTryBlocks(ref block, _blocks.GetCommonBlock(block, target));

            // a fault handler is left out at its own place, because only the copies are executed
            if (_faultHandlers.TryGetValue(i, out var handler) && handler != currentHandler)
            {
                i = handler.End;
                continue;
            }

            for (var depth = _blocks[block].Depth; depth < _blocks[target].Depth; depth++)
                _items.Add(new(LayoutItemKind.TryBegin, i));

            block = target;
            if (currentHandler is { } current && current.RethrowsAt(_code, _states, i))
            {
                _items.Add(new(LayoutItemKind.FaultExit, i));
                i += current.RethrowLength;
                continue;
            }

            var rangeEnd = FindRangeEnd(i, end, block, currentHandler);
            _items.Add(new(LayoutItemKind.Instructions, i, rangeEnd));
            _instructionCount += rangeEnd - i;
            i = rangeEnd;
        }

        EndTryBlocks(ref block, outerBlock);
        CheckLimits();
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
            if (_blocks.GetBlock(i) != block || _faultHandlers.ContainsKey(i) || currentHandler is { } current && current.RethrowsAt(_code, _states, i))
                return i;

        return end;
    }

    /// <summary>
    /// Ends try blocks with their handlers, beginning with the innermost one.
    /// </summary>
    /// <param name="block">The innermost block. Receives the one that is still open afterwards.</param>
    /// <param name="outerBlock">The block that doesn't end.</param>
    void EndTryBlocks(ref int block, int outerBlock)
    {
        for (; block != outerBlock && !_hasTooManyCopies; block = _blocks[block].Parent)
        {
            if (!_faultHandlers.TryGetValue(_blocks[block].Handler, out var handler))
            {
                _items.Add(new(LayoutItemKind.Catch, _blocks[block].Handler, CatchType: _blocks[block].CatchType));
                _items.Add(new(LayoutItemKind.TryEnd));
                continue;
            }

            var isSynchronized = !_synchronizedBlocks.IsEmpty && _synchronizedBlocks[block];
            _items.Add(new(isSynchronized ? LayoutItemKind.FinallyBegin : LayoutItemKind.FaultBegin, handler.Start, handler.End));

            _nestedHandlerCount++;
            CheckLimits();
            AddInstructions(handler.Start, handler.End, _blocks.GetBlock(handler.Handler), handler);
            _nestedHandlerCount--;

            _items.Add(new(LayoutItemKind.TryEnd));
        }
    }

    /// <summary>
    /// Finds out whether the copies of the fault handlers have become too many.
    /// </summary>
    void CheckLimits()
    {
        // without copies there are at most a beginning, a handler and an end for each try block
        _hasTooManyCopies |= _nestedHandlerCount > MaxNestedHandlers
            || _instructionCount > MaxCopies * _code.Count + SpareInstructions
            || _items.Count > MaxCopies * (_code.Count + 3 * _blocks.Count) + SpareInstructions;
    }

}
