using System;
using System.Collections.Generic;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Finds the exception handlers that can become fault handlers.
/// </summary>
/// <remarks>
/// <para>
/// Two things are necessary. Nothing may happen to the exception but that it is thrown again at the end, because a fault handler of .NET doesn't have
/// it. And the instructions must be protected by the same handlers as the try block that they belong to, because they are written directly after it.
/// That can only be decided when there are try blocks.
/// </para>
/// <para>
/// A third one is about handlers that invoke a method. A fault handler is executed while the stack of the code that threw is still there. If the method
/// throws an exception that gets to such a handler as well, and so on, the stack overflows after about a hundred levels, and the process ends. So the try
/// block must not be inside of another one, and the handler must not throw an exception in a try block of its own. The others are fault or finally
/// handlers with the first compiler, so it has the same limit there.
/// </para>
/// </remarks>
static class FaultHandlers
{

    /// <summary>
    /// The number of handlers up to which working memory is allocated with stackalloc.
    /// </summary>
    const int StackallocThreshold = 16;

    #region Instructions

    /// <summary>
    /// Finds the handlers that throw the exception again, and do nothing else with it.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="branches">All branches of the method.</param>
    /// <param name="buffers">Its fault handlers receive the result.</param>
    public static void FindCandidates(JvmCode code, ReadOnlySpan<InstructionState> states, ReadOnlySpan<Branch> branches, LayoutBuffers buffers)
    {
        var (candidates, examined) = (buffers.FaultHandlers, buffers.ExaminedHandlers);
        candidates.Clear();
        examined.Clear();
        foreach (ref readonly var entry in code.ExceptionTable)
            if (entry.CatchType.IsNil && examined.Add(entry.Handler) && Recognize(code, states, branches, entry.Handler) is { } handler)
                candidates.Add(entry.Handler, handler);
    }

    /// <summary>
    /// Gets the fault handler that an exception handler can become. Until the exception is thrown again, it is in a local variable, or it stays on the
    /// operand stack.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="branches"></param>
    /// <param name="handler">The index of the first instruction.</param>
    /// <returns><c>null</c> if something else can happen to the exception.</returns>
    static FaultHandler? Recognize(JvmCode code, ReadOnlySpan<InstructionState> states, ReadOnlySpan<Branch> branches, int handler)
    {
        var candidate = code[handler].OpCode == OpCode.Astore
            ? new FaultHandler(handler, handler + 1, code.Count, code[handler].LocalIndex)
            : new FaultHandler(handler, handler, code.Count, FaultHandler.OnOperandStack);

        for (var i = candidate.Start; i < code.Count; i++)
        {
            // a return drops the exception. After another store there is something else in the variable, and at a merge point every value on the stack is
            // a new one
            ref readonly var instruction = ref code[i];
            var isLost = candidate.KeepsExceptionOnStack
                ? states[i].MergePointNumber != MergePoint.None && i != handler
                : instruction.OpCode == OpCode.Astore && instruction.LocalIndex == candidate.ExceptionLocal;
            if (instruction.IsReturn || isLost)
                return null;

            if (!candidate.RethrowsAt(code, states, i))
                continue;

            // it may only be loaded to throw it again
            var end = i + candidate.RethrowLength;
            if (code[end - 1].OpCode != OpCode.Athrow)
                return null;

            // the handler goes on if a branch leads further down
            if (!BranchesPast(branches, handler, end))
                return CanBeMoved(code, states, branches, handler, end) ? candidate with { End = end } : null;
        }

        return null;
    }

    /// <summary>
    /// Gets whether an instruction of a handler branches to one after its end.
    /// </summary>
    /// <param name="branches"></param>
    /// <param name="start"></param>
    /// <param name="end"></param>
    /// <returns></returns>
    static bool BranchesPast(ReadOnlySpan<Branch> branches, int start, int end)
    {
        foreach (var branch in branches)
            if (branch.Source >= start && branch.Source < end && branch.Target >= end)
                return true;

        return false;
    }

    /// <summary>
    /// Gets whether the instructions of a handler can stand after the try block instead: nothing else leads into them or out of them, and no
    /// try block begins or ends in their middle.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="branches"></param>
    /// <param name="start"></param>
    /// <param name="end"></param>
    /// <returns></returns>
    static bool CanBeMoved(JvmCode code, ReadOnlySpan<InstructionState> states, ReadOnlySpan<Branch> branches, int start, int end)
    {
        // the instruction before falls through to the handler
        if (start > 0 && states[start - 1].IsReachable && code[start - 1].CanFallThrough)
            return false;

        // no branch may lead into the handler or out of it, and none back to its beginning, where the exception has to be on the stack
        foreach (var (source, target) in branches)
        {
            var isFromInside = source >= start && source < end;
            var isToInside = target >= start && target < end;
            if (isFromInside != isToInside || isFromInside && target == start)
                return false;
        }

        var selfProtectionEnd = GetSelfProtectionEnd(code, start);
        foreach (var entry in code.ExceptionTable)
            if (entry.Handler == start ? !AllowsFaultHandler(entry, selfProtectionEnd, end) : !AllowsMoving(code, entry, start, end))
                return false;

        return true;
    }

    /// <summary>
    /// Gets up to where a handler may protect its own instructions. A fault handler can't do that, so it must not make a difference.
    /// </summary>
    /// <remarks>
    /// Java compilers let a handler protect its own beginning. That means nothing as long as it can't throw. The release of a lock can, if the thread doesn't
    /// have the lock, and then Java executes the handler again and again. Here the exception goes on.
    /// </remarks>
    /// <param name="code"></param>
    /// <param name="handler">The index of the first instruction of the handler. It ends with an athrow.</param>
    /// <returns>The index of the first instruction that the handler must not protect.</returns>
    static int GetSelfProtectionEnd(JvmCode code, int handler)
    {
        // the store of the exception, and after it the jsr of an old compiler, which has become a goto, or the release of a lock
        var i = code[handler].OpCode == OpCode.Astore ? handler + 1 : handler;
        return code.GetRange(i, code.Count) switch
        {
            [{ OpCode: OpCode.Goto }, ..] => i + 1,
            [{ OpCode: OpCode.Aload }, { OpCode: OpCode.MonitorExit }, ..] => i + 2,
            _ => i,
        };
    }

    /// <summary>
    /// Gets whether a handler can become a fault handler for an entry of the exception table that leads to it. A fault handler gets every exception, and
    /// doesn't protect itself.
    /// </summary>
    /// <param name="entry"></param>
    /// <param name="selfProtectionEnd">The index of the first instruction that the handler must not protect.</param>
    /// <param name="end">The index after the last instruction of the handler.</param>
    /// <returns></returns>
    static bool AllowsFaultHandler(in JvmExceptionTableEntry entry, int selfProtectionEnd, int end)
    {
        var protectsHandler = entry.Start < end && entry.End > selfProtectionEnd;
        return entry.CatchType.IsNil && !protectsHandler;
    }

    /// <summary>
    /// Gets whether a handler can be moved without changing what an entry of the exception table that leads to another handler protects.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="entry"></param>
    /// <param name="start">The index of the first instruction of the handler.</param>
    /// <param name="end">The index after its last one.</param>
    /// <returns></returns>
    static bool AllowsMoving(JvmCode code, in JvmExceptionTableEntry entry, int start, int end)
    {
        // if it leads to an athrow of the handler, that one can also throw another exception
        if (entry.Handler > start && entry.Handler < end)
            return entry.Start >= start && entry.End <= end && code[entry.Handler].OpCode != OpCode.Athrow;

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
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="loadCounts">How many instructions load each CIL variable, by its number.</param>
    /// <param name="branches"></param>
    /// <param name="blocks">The try blocks that have been created with these handlers.</param>
    /// <returns>Whether a handler has been removed.</returns>
    public static bool RemoveUnsuitable(Dictionary<int, FaultHandler> handlers, JvmCode code, ReadOnlySpan<InstructionState> states, ReadOnlySpan<int> loadCounts, ReadOnlySpan<Branch> branches, TryBlockTree blocks)
    {
        var count = handlers.Count;
        for (var i = 1; i < blocks.Count; i++)
            if (handlers.TryGetValue(blocks[i].Handler, out var handler) && !HasSameHandlers(blocks, blocks[i].Parent, blocks.GetBlock(handler.Handler)))
                handlers.Remove(handler.Handler);

        if (handlers.Count != count)
            return true;

        // a dictionary can't be changed while one goes through it
        Span<FaultHandler> candidates = count <= StackallocThreshold ? stackalloc FaultHandler[StackallocThreshold] : new FaultHandler[count];
        candidates = candidates.Slice(0, count);
        var index = 0;
        foreach (var handler in handlers.Values)
            candidates[index++] = handler;

        foreach (var handler in candidates)
            if (IsUnsuitable(handler, handlers.Values, code, states, loadCounts, branches, blocks))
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
        while (first != TryBlockTree.Method && second != TryBlockTree.Method && blocks[first].Handler == blocks[second].Handler && blocks[first].CatchType == blocks[second].CatchType)
            (first, second) = (blocks[first].Parent, blocks[second].Parent);

        return first == second;
    }

    /// <summary>
    /// Gets whether a handler can't become a fault handler after all: it could need too much of the stack, something else than its athrow needs the
    /// exception, or it throws it again at a place where a fault handler can't end.
    /// </summary>
    /// <param name="handler"></param>
    /// <param name="others"></param>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="loadCounts"></param>
    /// <param name="branches"></param>
    /// <param name="blocks"></param>
    /// <returns></returns>
    static bool IsUnsuitable(FaultHandler handler, Dictionary<int, FaultHandler>.ValueCollection others, JvmCode code, ReadOnlySpan<InstructionState> states, ReadOnlySpan<int> loadCounts, ReadOnlySpan<Branch> branches, TryBlockTree blocks)
    {
        // either both the handler and its try block are inside of another one, or neither is
        if (handler.InvokesMethod(code) && (blocks.IsInTryBlock(handler.Handler) || ThrowsInTryBlock(handler, code, states, blocks)))
            return true;

        var loadCount = 0;
        for (var i = handler.Start; i < handler.End; i++)
        {
            if (!handler.RethrowsAt(code, states, i))
                continue;

            // endfinally can't be inside of a try block in the handler
            loadCount++;
            var athrow = i + handler.RethrowLength - 1;
            if (blocks.GetBlock(i) != blocks.GetBlock(handler.Handler) || blocks.GetBlock(athrow) != blocks.GetBlock(handler.Handler))
                return true;

            // something branches between the load and the athrow
            if (!handler.KeepsExceptionOnStack && IsBranchTarget(branches, athrow))
                return true;

            // it would end the other handler
            foreach (var other in others)
                if (other.Handler > handler.Handler && other.Contains(i))
                    return true;
        }

        // A handler around this one may use the exception that this one throws. Eclipse compiles try-with-resources like that. But nothing else
        // may load the variable that this one has stored it in.
        return !handler.KeepsExceptionOnStack && loadCounts[states[handler.Handler].Variable.Number] != loadCount;
    }

    /// <summary>
    /// Gets whether a handler that isn't inside of a try block contains one with an athrow. The javac of Java 8 writes that for try-with-resources.
    /// </summary>
    /// <param name="handler"></param>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="blocks"></param>
    /// <returns></returns>
    static bool ThrowsInTryBlock(FaultHandler handler, JvmCode code, ReadOnlySpan<InstructionState> states, TryBlockTree blocks)
    {
        for (var i = handler.Start; i < handler.End; i++)
            if (code[i].OpCode == OpCode.Athrow && states[i].IsReachable && blocks.IsInTryBlock(i))
                return true;

        return false;
    }

    /// <summary>
    /// Gets whether something branches to an instruction.
    /// </summary>
    /// <param name="branches"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    static bool IsBranchTarget(ReadOnlySpan<Branch> branches, int index)
    {
        foreach (var branch in branches)
            if (branch.Target == index)
                return true;

        return false;
    }

    #endregion

}
