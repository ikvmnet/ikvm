using System;
using System.Collections.Generic;

using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Decides in which order the instructions of a method are written, and where its try blocks begin and end.
/// </summary>
/// <remarks>
/// The order is that of the Java code, with one exception: in .NET a handler has to stand directly after its try block. For a catch handler a
/// few instructions are enough that hand the exception over. The instructions of a fault handler are copied after every block that needs
/// them, and left out at their own place.
/// </remarks>
sealed class MethodLayoutBuilder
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
    /// How often the try blocks may be created again because a handler can't become a fault handler. After that there are no fault handlers.
    /// </summary>
    const int MaxRounds = 100;

    /// <summary>
    /// How many fault handlers may be nested. <see cref="TryAdd"/> calls itself for each of them.
    /// </summary>
    const int MaxNestedHandlers = 100;

    readonly MethodAnalysis _analysis;
    readonly JvmCode _code;
    readonly Dictionary<int, FaultHandler> _faultHandlers;
    readonly TryBlockTree _blocks;
    readonly HashSet<int> _synchronizedBlocks;
    readonly List<LayoutItem> _items;
    int _instructionCount;
    int _nestedHandlerCount;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="faultHandlers">The fault handlers by their first instruction.</param>
    /// <param name="blocks"></param>
    /// <param name="layout"></param>
    MethodLayoutBuilder(MethodAnalysis analysis, Dictionary<int, FaultHandler> faultHandlers, TryBlockTree blocks, MethodLayout layout)
    {
        _analysis = analysis;
        _code = analysis.Code;
        _faultHandlers = faultHandlers;
        _blocks = blocks;

        layout.Clear();
        layout.Blocks = blocks;
        _items = layout.Items;
        _synchronizedBlocks = new SynchronizedBlockFinder(analysis, blocks, faultHandlers).Find(layout.RemovedReleases);
    }

    /// <summary>
    /// Creates the layout of a method: the order of its instructions, its try blocks, and the merge points that get the operand stack in CIL
    /// variables.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="getLoadCount">Gets how many instructions load the value that an instruction stores in a local variable.</param>
    /// <param name="layout">Receives the result.</param>
    /// <exception cref="BytecodeVerificationException">The method would need too many try blocks.</exception>
    public static void Build(MethodAnalysis analysis, Func<int, int> getLoadCount, MethodLayout layout)
    {
        if (analysis.Code.ExceptionTable.Length > 0)
        {
            BuildWithTryBlocks(analysis, getLoadCount, layout);
        }
        else
        {
            layout.Clear();
            layout.Items.Add(new(LayoutItemKind.Instructions, 0, analysis.Code.Count));
        }

        layout.SetPassesStackInVariables(EmptyStackFinder.Find(analysis, layout.Blocks));
    }

    /// <summary>
    /// Creates the layout of a method with exception handlers. Those that only clean up become fault handlers, unless their copies get too
    /// large.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="getLoadCount"></param>
    /// <param name="layout"></param>
    static void BuildWithTryBlocks(MethodAnalysis analysis, Func<int, int> getLoadCount, MethodLayout layout)
    {
        var branches = FindBranches(analysis);
        var finder = new FaultHandlerFinder(analysis, branches, getLoadCount);
        var faultHandlers = finder.FindCandidates();

        // which handlers are suitable depends on the try blocks, and where those end depends on the handlers
        var blocks = new TryBlockBuilder(analysis, branches, faultHandlers).Build();
        for (var i = 0; finder.RemoveUnsuitable(faultHandlers, blocks); i++)
        {
            if (i == MaxRounds)
                faultHandlers.Clear();

            blocks = new TryBlockBuilder(analysis, branches, faultHandlers).Build();
        }

        if (new MethodLayoutBuilder(analysis, faultHandlers, blocks, layout).TryAdd(0, analysis.Code.Count, TryBlockTree.Method))
            return;

        // without fault handlers every instruction is only written once
        faultHandlers.Clear();
        blocks = new TryBlockBuilder(analysis, branches, faultHandlers).Build();
        new MethodLayoutBuilder(analysis, faultHandlers, blocks, layout).TryAdd(0, analysis.Code.Count, TryBlockTree.Method);
    }

    /// <summary>
    /// Finds all branches of the instructions that can be executed.
    /// </summary>
    /// <param name="analysis"></param>
    /// <returns></returns>
    static List<Branch> FindBranches(MethodAnalysis analysis)
    {
        var branches = new List<Branch>();
        for (var i = 0; i < analysis.Code.Count; i++)
            if (analysis[i].IsReachable)
                foreach (var target in analysis.Code.GetBranchTargets(i))
                    branches.Add(new(i, target));

        return branches;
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
            if (!_analysis[i].IsReachable)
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
    int FindRangeEnd(int start, int end, int block, FaultHandler? currentHandler)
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
            var entry = _blocks.GetEntry(block);
            if (!_faultHandlers.TryGetValue(entry.Handler, out var handler))
            {
                _items.Add(new(LayoutItemKind.Catch, entry.Handler, CatchType: entry.CatchType));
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
    bool IsTooMuch => _instructionCount > MaxCopies * _code.Count + SpareInstructions || _nestedHandlerCount > MaxNestedHandlers;

}
