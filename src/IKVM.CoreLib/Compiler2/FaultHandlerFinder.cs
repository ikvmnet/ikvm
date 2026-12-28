using System;
using System.Collections.Generic;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Finds the exception handlers that can become fault handlers.
/// </summary>
/// <remarks>
/// Three things are necessary: the instructions have to look like what Java compilers write for finally and synchronized, they must be
/// protected by the same handlers as the try block that they belong to, because in .NET they stand directly after it, and only the athrow at
/// the end may use the exception, because a fault handler doesn't have it. The last two can only be decided when there are try blocks.
/// </remarks>
sealed class FaultHandlerFinder
{

    readonly MethodAnalysis _analysis;
    readonly JvmCode _code;
    readonly List<Branch> _branches;
    readonly Func<int, int> _getLoadCount;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="branches">All branches of the method.</param>
    /// <param name="getLoadCount">Gets how many instructions load the value that an instruction stores in a local variable.</param>
    public FaultHandlerFinder(MethodAnalysis analysis, List<Branch> branches, Func<int, int> getLoadCount)
    {
        _analysis = analysis;
        _code = analysis.Code;
        _branches = branches;
        _getLoadCount = getLoadCount;
    }

    #region Instructions

    /// <summary>
    /// Finds the handlers whose instructions look like a fault handler.
    /// </summary>
    /// <returns>The handlers by their first instruction.</returns>
    public Dictionary<int, FaultHandler> FindCandidates()
    {
        var candidates = new Dictionary<int, FaultHandler>();
        foreach (var entry in _code.ExceptionTable)
            if (entry.CatchType == 0 && !candidates.ContainsKey(entry.Handler) && Recognize(entry.Handler) is { } handler)
                candidates.Add(entry.Handler, handler);

        return candidates;
    }

    /// <summary>
    /// Gets the fault handler that an exception handler can become, judging by its instructions.
    /// </summary>
    /// <param name="handler">The index of the first instruction.</param>
    /// <returns><c>null</c> if the instructions don't look like a fault handler.</returns>
    FaultHandler? Recognize(int handler)
    {
        // Eclipse leaves the exception on the stack while it releases a lock
        if (_code.GetRange(handler, _code.Count) is [{ OpCode: OpCode.Aload }, { OpCode: OpCode.MonitorExit }, { OpCode: OpCode.Athrow }, ..])
            return CanBeMoved(handler, handler + 3) ? new(handler, handler, handler + 3, FaultHandler.OnOperandStack) : null;

        // the other compilers store it in a local variable
        if (_code[handler].OpCode != OpCode.Astore)
            return null;

        var exceptionLocal = _code[handler].LocalIndex;
        for (var i = handler + 1; i < _code.Count; i++)
        {
            // a return drops the exception, and after another store there is something else in the variable
            ref readonly var instruction = ref _code[i];
            if (instruction.IsReturn || instruction.OpCode == OpCode.Astore && instruction.LocalIndex == exceptionLocal)
                return null;

            if (instruction.OpCode != OpCode.Aload || instruction.LocalIndex != exceptionLocal)
                continue;

            // it may only be loaded to throw it again
            if (_code[i + 1].OpCode != OpCode.Athrow)
                return null;

            // the handler goes on if a branch leads further down
            var end = i + 2;
            if (!BranchesPast(handler, end))
                return CanBeMoved(handler, end) ? new(handler, handler + 1, end, exceptionLocal) : null;
        }

        return null;
    }

    /// <summary>
    /// Gets whether an instruction of a handler branches to one after its end.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="end"></param>
    /// <returns></returns>
    bool BranchesPast(int start, int end)
    {
        foreach (var branch in _branches)
            if (branch.Source >= start && branch.Source < end && branch.Target >= end)
                return true;

        return false;
    }

    /// <summary>
    /// Gets whether the instructions of a handler can stand after the try block instead: nothing else leads into them or out of them, and no
    /// try block begins or ends in their middle.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="end"></param>
    /// <returns></returns>
    bool CanBeMoved(int start, int end)
    {
        // the instruction before falls through to the handler
        if (start > 0 && _analysis[start - 1].IsReachable && _code[start - 1].CanFallThrough)
            return false;

        // no branch may lead into the handler or out of it, and none back to its beginning, where the exception has to be on the stack
        foreach (var (source, target) in _branches)
        {
            var isFromInside = source >= start && source < end;
            var isToInside = target >= start && target < end;
            if (isFromInside != isToInside || isFromInside && target == start)
                return false;
        }

        foreach (var entry in _code.ExceptionTable)
            if (entry.Handler == start ? !AllowsFaultHandler(entry, start, end) : !AllowsMoving(entry, start, end))
                return false;

        return true;
    }

    /// <summary>
    /// Gets whether a handler can become a fault handler for an entry of the exception table that leads to it.
    /// </summary>
    /// <param name="entry"></param>
    /// <param name="start">The index of the first instruction of the handler.</param>
    /// <param name="end">The index after its last one.</param>
    /// <returns></returns>
    bool AllowsFaultHandler(in JvmExceptionTableEntry entry, int start, int end)
    {
        if (entry.CatchType != 0)
            return false;

        // Java compilers let the handler protect its own first instructions. That means nothing as long as those can't throw. monitorexit can,
        // if another thread has the lock, and then Java would execute the handler again and again. Here the exception goes on.
        for (var i = Math.Max(start, entry.Start); i < Math.Min(end, entry.End); i++)
            if (_code[i].OpCode is not (OpCode.Astore or OpCode.Aload or OpCode.MonitorExit or OpCode.Goto))
                return false;

        return true;
    }

    /// <summary>
    /// Gets whether a handler can be moved without changing what an entry of the exception table that leads to another handler protects.
    /// </summary>
    /// <param name="entry"></param>
    /// <param name="start">The index of the first instruction of the handler.</param>
    /// <param name="end">The index after its last one.</param>
    /// <returns></returns>
    static bool AllowsMoving(in JvmExceptionTableEntry entry, int start, int end)
    {
        if (entry.Handler > start && entry.Handler < end)
            return entry.Start >= start && entry.End <= end;

        var isAround = entry.Start <= start && entry.End >= end;
        var isOutside = entry.End <= start || entry.Start >= end;
        return isAround || isOutside;
    }

    #endregion

    #region Try blocks

    /// <summary>
    /// Removes the handlers that can't be moved after their try blocks, or if there are none, those that can't become fault handlers for another
    /// reason. What is removed is ordinary code, so the try blocks have to be created again.
    /// </summary>
    /// <param name="handlers"></param>
    /// <param name="blocks">The try blocks that have been created with these handlers.</param>
    /// <returns>Whether a handler has been removed.</returns>
    public bool RemoveUnsuitable(Dictionary<int, FaultHandler> handlers, TryBlockTree blocks)
    {
        var count = handlers.Count;
        for (var i = 1; i < blocks.Count; i++)
            if (handlers.TryGetValue(blocks.GetEntry(i).Handler, out var handler) && !HasSameHandlers(blocks, blocks[i].Parent, blocks.GetBlock(handler.Handler)))
                handlers.Remove(handler.Handler);

        if (handlers.Count == count)
            foreach (var handler in new List<FaultHandler>(handlers.Values))
                if (IsUnsuitable(handler, handlers.Values, blocks))
                    handlers.Remove(handler.Handler);

        return handlers.Count != count;
    }

    /// <summary>
    /// Gets whether the exceptions that are thrown in two blocks go to the same handlers.
    /// </summary>
    /// <param name="blocks"></param>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    static bool HasSameHandlers(TryBlockTree blocks, int first, int second)
    {
        while (first != TryBlockTree.Method && second != TryBlockTree.Method && blocks.GetEntry(first).HasSameHandlerAs(blocks.GetEntry(second)))
            (first, second) = (blocks[first].Parent, blocks[second].Parent);

        return first == second;
    }

    /// <summary>
    /// Gets whether a handler can't become a fault handler, although its instructions look like one: something else than its athrow needs the
    /// exception, or it throws it again at a place where a fault handler can't end.
    /// </summary>
    /// <param name="handler"></param>
    /// <param name="others"></param>
    /// <param name="blocks"></param>
    /// <returns></returns>
    bool IsUnsuitable(FaultHandler handler, IEnumerable<FaultHandler> others, TryBlockTree blocks)
    {
        var loadCount = 0;
        for (var i = handler.Start; i < handler.End; i++)
        {
            // the exception would have to be on the stack at the merge point, but .NET doesn't give it to a fault handler
            if (handler.KeepsExceptionOnStack && _analysis[i].MergePoint != null && i != handler.Handler)
                return true;

            if (!_analysis[i].IsReachable || !handler.RethrowsAt(_code, i))
                continue;

            // endfinally can't be inside of a try block in the handler
            loadCount++;
            if (blocks.GetBlock(i) != blocks.GetBlock(handler.Handler))
                return true;

            // something branches between the load and the athrow
            if (!handler.KeepsExceptionOnStack && _branches.Exists(branch => branch.Target == i + 1))
                return true;

            // it would end the other handler
            foreach (var other in others)
                if (other.Handler > handler.Handler && other.Contains(i))
                    return true;
        }

        // A handler around this one may use the exception that this one throws. Eclipse compiles try-with-resources like that. But nothing else
        // may load the variable that this one has stored it in.
        return !handler.KeepsExceptionOnStack && _getLoadCount(handler.Handler) != loadCount;
    }

    #endregion

}
