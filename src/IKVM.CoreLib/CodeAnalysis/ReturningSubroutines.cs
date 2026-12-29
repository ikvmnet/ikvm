using System.Collections;
using System.Collections.Generic;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Finds the subroutines of a method that can return to the jsr that calls them.
/// </summary>
/// <remarks>
/// <para>
/// A subroutine can return if its first instruction can lead to a ret for the local variable with its address. The search begins at each ret and
/// goes backwards, so it only comes to the code of the subroutine itself and of those that it calls.
/// </para>
/// <para>
/// The instruction after a jsr can only be executed if that subroutine returns, too. As long as this isn't known, the search doesn't go on from
/// there to the jsr. It does so later, when it has found that subroutine.
/// </para>
/// </remarks>
ref struct ReturningSubroutines
{

    /// <summary>
    /// Stands for every local variable. A subroutine whose first instruction doesn't store its address may have it in any of them.
    /// </summary>
    const int AnyLocal = -1;

    /// <summary>
    /// The highest number of steps. No Java compiler writes a method that needs nearly as many, but with many exception handlers and subroutines a
    /// class file could be made so that the search takes hours.
    /// </summary>
    const int MaxStepCount = 1 << 26;

    readonly JvmCode _code;

    /// <summary>
    /// The instructions that branch to each instruction, without the calls of subroutines, or <c>null</c> if there are none.
    /// </summary>
    readonly List<int>?[] _branches;

    /// <summary>
    /// The jsr instructions that call each subroutine, by the index of its first instruction. For all other instructions it is <c>null</c>.
    /// </summary>
    readonly List<int>?[] _calls;

    /// <summary>
    /// The entries of the exception table for each handler, or <c>null</c> if an instruction doesn't begin one.
    /// </summary>
    readonly List<JvmExceptionTableEntry>?[] _handlers;

    /// <summary>
    /// The instructions that can lead to a ret, for each local variable that has the address of a subroutine.
    /// </summary>
    readonly Dictionary<int, BitArray> _reached;

    /// <summary>
    /// The instructions that have been reached, but whose predecessors have not been looked at yet, each with the local variable of the ret.
    /// </summary>
    readonly Stack<(int Index, int LocalIndex)> _pending;

    /// <summary>
    /// For each instruction whether it begins a subroutine that has been found.
    /// </summary>
    readonly bool[] _returning;

    /// <summary>
    /// How many steps the search has made.
    /// </summary>
    int _stepCount;

    /// <summary>
    /// Initializes a new instance, which is the state of one search.
    /// </summary>
    /// <param name="code"></param>
    ReturningSubroutines(JvmCode code)
    {
        _code = code;
        _reached = [];
        _pending = new();
        _branches = new List<int>?[code.Count + 1];
        _calls = new List<int>?[code.Count + 1];
        _handlers = new List<JvmExceptionTableEntry>?[code.Count + 1];
        _returning = new bool[code.Count + 1];

        foreach (var entry in code.ExceptionTable)
            (_handlers[entry.Handler] ??= []).Add(entry);

        for (var i = 0; i <= code.Count; i++)
            foreach (var target in code.GetBranchTargets(i))
                ((code[i].OpCode == OpCode.Jsr ? _calls : _branches)[target] ??= []).Add(i);

        for (var i = 0; i <= code.Count; i++)
            if (_calls[i] != null && GetAddressLocal(i) is { } localIndex)
                _reached[localIndex] = new(code.Count + 1);
    }

    /// <summary>
    /// Finds the subroutines of a method that can return.
    /// </summary>
    /// <param name="code"></param>
    /// <returns>For each instruction whether it begins one.</returns>
    /// <exception cref="BytecodeVerificationException"></exception>
    public static bool[] Find(JvmCode code)
    {
        var subroutines = new ReturningSubroutines(code);
        subroutines.Search();
        return subroutines._returning;
    }

    /// <summary>
    /// Gets the local variable in which a subroutine stores its address.
    /// </summary>
    /// <param name="entry">The index of its first instruction.</param>
    /// <returns><c>null</c> if it drops the address, so that it can't return.</returns>
    int? GetAddressLocal(int entry) => _code[entry].OpCode switch
    {
        OpCode.Astore => _code[entry].LocalIndex,
        OpCode.Pop => null,
        _ => AnyLocal,
    };

    /// <summary>
    /// Goes back from each ret as far as possible.
    /// </summary>
    void Search()
    {
        for (var i = 0; i < _code.Count; i++)
        {
            if (_code[i].OpCode != OpCode.Ret)
                continue;

            Reach(i, _code[i].LocalIndex);
            Reach(i, AnyLocal);
        }

        while (_pending.Count > 0)
        {
            var (index, localIndex) = _pending.Pop();
            ReachPredecessors(index, localIndex);
            if (_calls[index] is { } calls)
                ReachCalls(index, calls, localIndex);
        }
    }

    /// <summary>
    /// Notes that an instruction can lead to a ret.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="localIndex">The local variable of the ret. Nothing happens if it never has the address of a subroutine.</param>
    void Reach(int index, int localIndex)
    {
        if (++_stepCount > MaxStepCount)
            throw new BytecodeVerificationException(default, "Too many exception handlers in a method with subroutines");

        if (!_reached.TryGetValue(localIndex, out var reached) || reached[index])
            return;

        reached[index] = true;
        _pending.Push((index, localIndex));
    }

    /// <summary>
    /// Goes on with the instructions after which another one can be executed.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="localIndex"></param>
    void ReachPredecessors(int index, int localIndex)
    {
        if (index > 0 && (_code[index - 1].CanFallThrough || _code[index - 1].OpCode == OpCode.Jsr && _returning[_code[index - 1].BranchTarget]))
            Reach(index - 1, localIndex);

        foreach (var source in _branches[index] ?? [])
            Reach(source, localIndex);

        foreach (var entry in _handlers[index] ?? [])
            for (var i = entry.Start; i < entry.End; i++)
                Reach(i, localIndex);
    }

    /// <summary>
    /// Goes on with the calls of a subroutine whose first instruction can lead to a ret.
    /// </summary>
    /// <param name="entry">The index of its first instruction.</param>
    /// <param name="calls">The jsr instructions that call it.</param>
    /// <param name="localIndex"></param>
    void ReachCalls(int entry, List<int> calls, int localIndex)
    {
        var returnsHere = GetAddressLocal(entry) == localIndex;

        // now the instructions after its calls can be executed, and other searches may be waiting there
        if (returnsHere && !_returning[entry])
        {
            _returning[entry] = true;
            foreach (var call in calls)
                foreach (var reached in _reached)
                    if (reached.Value[call + 1])
                        Reach(call, reached.Key);
        }

        // A ret can also return from several subroutines at once: from the one that contains it, and from those that have called this one. That
        // isn't possible if this one has overwritten their address.
        if (!returnsHere || localIndex == AnyLocal)
            foreach (var call in calls)
                Reach(call, localIndex);
    }

}
