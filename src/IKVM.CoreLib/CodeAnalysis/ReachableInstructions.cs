using System;
using System.Collections.Generic;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The instructions that can be executed after a certain one, judging only by where each instruction can lead.
/// </summary>
sealed class ReachableInstructions
{

    readonly JvmCode _code;
    readonly bool[] _isReachable;

    /// <summary>
    /// The instructions that have been reached, but whose successors have not been looked at yet.
    /// </summary>
    readonly Stack<int> _pending = new();

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="start">The index of the instruction that is executed first.</param>
    /// <param name="entersSubroutine">
    /// Whether a jsr leads into the subroutine whose first instruction has the given index. If this is left out, every jsr does.
    /// </param>
    /// <param name="subroutineReturns">
    /// Whether that subroutine returns, so that the instruction after the jsr can be executed. If this is left out, none does.
    /// </param>
    public ReachableInstructions(JvmCode code, int start, Func<int, bool>? entersSubroutine = null, Func<int, bool>? subroutineReturns = null)
    {
        _code = code;
        _isReachable = new bool[code.Count + 1];

        Reach(start);
        while (_pending.Count > 0)
        {
            while (_pending.Count > 0)
                ReachSuccessors(_pending.Pop(), entersSubroutine, subroutineReturns);

            // a handler can be executed as soon as one of the instructions that it protects can, and may lead to instructions that others protect
            ReachExceptionHandlers();
        }
    }

    /// <summary>
    /// Gets whether an instruction can be executed.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool this[int index] => _isReachable[index];

    /// <summary>
    /// Marks an instruction as reachable.
    /// </summary>
    /// <param name="index"></param>
    void Reach(int index)
    {
        if (_isReachable[index])
            return;

        _isReachable[index] = true;
        _pending.Push(index);
    }

    /// <summary>
    /// Marks the instructions that can be executed after another one.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="entersSubroutine"></param>
    /// <param name="subroutineReturns"></param>
    void ReachSuccessors(int index, Func<int, bool>? entersSubroutine, Func<int, bool>? subroutineReturns)
    {
        ref readonly var instruction = ref _code[index];
        var isCall = instruction.OpCode == OpCode.Jsr;

        if (instruction.CanFallThrough || isCall && subroutineReturns != null && subroutineReturns(instruction.BranchTarget))
            Reach(index + 1);

        if (isCall && entersSubroutine != null && !entersSubroutine(instruction.BranchTarget))
            return;

        foreach (var target in _code.GetBranchTargets(index))
            Reach(target);
    }

    /// <summary>
    /// Marks the exception handlers that can be executed: those that are active for an instruction which can be executed.
    /// </summary>
    void ReachExceptionHandlers()
    {
        foreach (var entry in _code.ExceptionTable)
            if (!_isReachable[entry.Handler] && Array.IndexOf(_isReachable, true, entry.Start, entry.End - entry.Start) >= 0)
                Reach(entry.Handler);
    }

}
