using System;
using System.Collections.Generic;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Finds the try blocks of synchronized statements that can have a finally handler instead of a fault handler.
/// </summary>
/// <remarks>
/// Java compilers release the lock in the handler, and also at every normal exit of the block. But a thread of .NET Framework can be
/// aborted between any two instructions, so also after the monitorexit of a normal exit, and then the fault handler would release the
/// lock once more. A finally handler releases it only once, and the monitorexit at each exit is left out.
/// </remarks>
static class SynchronizedBlocks
{

    /// <summary>
    /// Finds the blocks that can have a finally handler, and the releases of their locks that it makes unnecessary.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="blocks"></param>
    /// <param name="faultHandlers">The fault handlers by their first instruction.</param>
    /// <param name="removedReleases">Receives for each instruction whether it loads a lock whose release is left out. The monitorexit follows it.</param>
    /// <returns>For each block whether it can have a finally handler, by its number. Both arrays are empty if none can.</returns>
    public static bool[] Find(JvmCode code, ReadOnlySpan<InstructionState> states, TryBlockTree blocks, Dictionary<int, FaultHandler> faultHandlers, out bool[] removedReleases)
    {
        bool[] found = [];
        removedReleases = [];
        for (var i = 1; i < blocks.Count; i++)
        {
            if (!faultHandlers.TryGetValue(blocks[i].Handler, out var handler) || !OnlyReleasesLock(code, handler))
                continue;

            if (FindReleases(code, states, blocks, faultHandlers, i, code[handler.Start].LocalIndex) is not { } releases)
                continue;

            if (found.Length == 0)
                (found, removedReleases) = (new bool[blocks.Count], new bool[code.Count]);

            found[i] = true;
            foreach (var release in releases)
                removedReleases[release] = true;
        }

        return found;
    }

    /// <summary>
    /// Gets whether a handler does nothing but release a lock.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="handler"></param>
    /// <returns></returns>
    static bool OnlyReleasesLock(JvmCode code, FaultHandler handler) =>
        code.GetRange(handler.Start, handler.End) is [{ OpCode: OpCode.Aload }, { OpCode: OpCode.MonitorExit }, ..] range
        && range.Length == 2 + handler.RethrowLength;

    /// <summary>
    /// Finds where a block releases a lock at its normal exits.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="blocks"></param>
    /// <param name="faultHandlers"></param>
    /// <param name="block"></param>
    /// <param name="lockLocal">The local variable with the lock.</param>
    /// <returns>The loads of the lock, or <c>null</c> if there is an exit that doesn't release it.</returns>
    static List<int>? FindReleases(JvmCode code, ReadOnlySpan<InstructionState> states, TryBlockTree blocks, Dictionary<int, FaultHandler> faultHandlers, int block, int lockLocal)
    {
        // an exception handler of a block inside leads out, too. The blocks are numbered in the order in which they begin
        var (start, end) = (blocks[block].Start, blocks[block].End);
        for (var inner = block + 1; inner < blocks.Count && blocks[inner].Start < end; inner++)
            if (!faultHandlers.ContainsKey(blocks[inner].Handler) && !isInside(blocks[inner].Handler))
                return null;

        var releases = new List<int>();
        for (var i = start; i < end; i++)
        {
            if (!states[i].IsReachable)
                continue;

            // the finally handler releases what the variable holds at the end, so that has to be the same lock all the time
            ref readonly var instruction = ref code[i];
            if (instruction.OpCode == OpCode.Astore && instruction.LocalIndex == lockLocal)
                return null;

            // a return, or a goto that leaves the block: the lock has to be released directly before it, whichever way leads there
            if (instruction.IsReturn || instruction.OpCode == OpCode.Goto && !isInside(instruction.BranchTarget))
            {
                if (states[i].MergePointNumber != MergePoint.None || FindRelease(code, states, blocks, i, block, lockLocal) is not { } release)
                    return null;

                releases.Add(release);
                continue;
            }

            // Java compilers leave the block with nothing else. Another branch out of it has no release that could be left out
            foreach (var target in code.GetBranchTargets(i))
                if (!isInside(target))
                    return null;

            // falling through to the code after the block is an exit, too
            if (i == end - 1 && instruction.CanFallThrough)
            {
                if (FindRelease(code, states, blocks, end, block, lockLocal) is not { } release)
                    return null;

                releases.Add(release);
            }
        }

        return releases;

        bool isInside(int index) => index >= start && index < end;
    }

    /// <summary>
    /// Finds the load of the lock if its release is the last thing that a block does before an exit. The result of the method may be loaded in
    /// between.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="blocks"></param>
    /// <param name="exit">The index of the instruction that leaves the block, or of the one that is executed after it.</param>
    /// <param name="block"></param>
    /// <param name="lockLocal"></param>
    /// <returns></returns>
    static int? FindRelease(JvmCode code, ReadOnlySpan<InstructionState> states, TryBlockTree blocks, int exit, int block, int lockLocal)
    {
        var start = blocks[block].Start;
        var monitorExit = exit - 1;
        while (monitorExit > start && code[monitorExit].LoadsLocal && states[monitorExit].MergePointNumber == MergePoint.None)
            monitorExit--;

        var load = monitorExit - 1;
        if (load < start || blocks.GetBlock(load) != block || blocks.GetBlock(monitorExit) != block || states[monitorExit].MergePointNumber != MergePoint.None)
            return null;

        return code.GetRange(load, exit) is [{ OpCode: OpCode.Aload } loadLock, { OpCode: OpCode.MonitorExit }, ..] && loadLock.LocalIndex == lockLocal ? load : null;
    }

}
