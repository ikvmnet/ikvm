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
sealed class SynchronizedBlockFinder
{

    readonly MethodAnalysis _analysis;
    readonly JvmCode _code;
    readonly TryBlockTree _blocks;
    readonly Dictionary<int, FaultHandler> _faultHandlers;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="blocks"></param>
    /// <param name="faultHandlers">The fault handlers by their first instruction.</param>
    public SynchronizedBlockFinder(MethodAnalysis analysis, TryBlockTree blocks, Dictionary<int, FaultHandler> faultHandlers)
    {
        _analysis = analysis;
        _code = analysis.Code;
        _blocks = blocks;
        _faultHandlers = faultHandlers;
    }

    /// <summary>
    /// Finds the blocks that can have a finally handler, and the releases of their locks that it makes unnecessary.
    /// </summary>
    /// <param name="removedReleases">Receives the instructions that are left out: the load of the lock. The monitorexit follows it.</param>
    /// <returns>The numbers of the blocks that can have a finally handler.</returns>
    public HashSet<int> Find(HashSet<int> removedReleases)
    {
        var found = new HashSet<int>();
        for (var i = 1; i < _blocks.Count; i++)
        {
            if (!_faultHandlers.TryGetValue(_blocks.GetEntry(i).Handler, out var handler) || !OnlyReleasesLock(handler))
                continue;

            if (FindReleases(i, _code[handler.Start].LocalIndex) is not { } releases)
                continue;

            found.Add(i);
            removedReleases.UnionWith(releases);
        }

        return found;
    }

    /// <summary>
    /// Gets whether a handler does nothing but release a lock.
    /// </summary>
    /// <param name="handler"></param>
    /// <returns></returns>
    bool OnlyReleasesLock(FaultHandler handler) =>
        _code.GetRange(handler.Start, handler.End) is [{ OpCode: OpCode.Aload }, { OpCode: OpCode.MonitorExit }, ..] range
        && range.Length == 2 + handler.RethrowLength;

    /// <summary>
    /// Finds where a block releases a lock at its normal exits.
    /// </summary>
    /// <param name="block"></param>
    /// <param name="lockLocal">The local variable with the lock.</param>
    /// <returns>The loads of the lock, or <c>null</c> if there is an exit that doesn't release it.</returns>
    List<int>? FindReleases(int block, int lockLocal)
    {
        // an exception handler of a block inside leads out, too. The blocks are numbered in the order in which they begin
        var (start, end) = (_blocks[block].Start, _blocks[block].End);
        for (var inner = block + 1; inner < _blocks.Count && _blocks[inner].Start < end; inner++)
            if (!_faultHandlers.ContainsKey(_blocks.GetEntry(inner).Handler) && !isInside(_blocks.GetEntry(inner).Handler))
                return null;

        var releases = new List<int>();
        for (var i = start; i < end; i++)
        {
            if (!_analysis[i].IsReachable)
                continue;

            // the finally handler releases what the variable holds at the end, so that has to be the same lock all the time
            ref readonly var instruction = ref _code[i];
            if (instruction.OpCode == OpCode.Astore && instruction.LocalIndex == lockLocal)
                return null;

            // a return, or a goto that leaves the block: the lock has to be released directly before it, whichever way leads there
            if (instruction.IsReturn || instruction.OpCode == OpCode.Goto && !isInside(instruction.BranchTarget))
            {
                if (_analysis[i].MergePoint != null || FindRelease(i, block, lockLocal) is not { } release)
                    return null;

                releases.Add(release);
                continue;
            }

            // Java compilers leave the block with nothing else. Another branch out of it has no release that could be left out
            foreach (var target in _code.GetBranchTargets(i))
                if (!isInside(target))
                    return null;

            // falling through to the code after the block is an exit, too
            if (i == end - 1 && instruction.CanFallThrough)
            {
                if (FindRelease(end, block, lockLocal) is not { } release)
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
    /// <param name="exit">The index of the instruction that leaves the block, or of the one that is executed after it.</param>
    /// <param name="block"></param>
    /// <param name="lockLocal"></param>
    /// <returns></returns>
    int? FindRelease(int exit, int block, int lockLocal)
    {
        var start = _blocks[block].Start;
        var monitorExit = exit - 1;
        while (monitorExit > start && _code[monitorExit].LoadsLocal && _analysis[monitorExit].MergePoint == null)
            monitorExit--;

        var load = monitorExit - 1;
        if (load < start || _blocks.GetBlock(load) != block || _blocks.GetBlock(monitorExit) != block || _analysis[monitorExit].MergePoint != null)
            return null;

        return _code[load].OpCode == OpCode.Aload && _code[load].LocalIndex == lockLocal && _code[monitorExit].OpCode == OpCode.MonitorExit ? load : null;
    }

}
