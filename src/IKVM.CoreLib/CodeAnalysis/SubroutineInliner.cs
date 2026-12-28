using System;
using System.Collections.Generic;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Gives every call of a subroutine a copy of the subroutine.
/// </summary>
/// <remarks>
/// <para>
/// Before Java 6, compilers wrote a finally block only once, as a subroutine: jsr branches to it and pushes the address of the instruction
/// after itself, and ret goes on there. Neither a stack map frame nor .NET can express that, so javac has copied finally blocks since
/// then, and class files since Java 7 must not contain these instructions any more.
/// </para>
/// <para>
/// Each copy follows the jsr that calls it, and may contain others. Afterwards every ret always returns to the same instruction. If no ret
/// can be reached from a subroutine, because the finally block ends with a return, for example, calling it is only a branch, and it isn't
/// copied.
/// </para>
/// </remarks>
sealed class SubroutineInliner
{

    /// <summary>
    /// The highest number of instructions of all copies together. Subroutines that call each other multiply.
    /// </summary>
    const int MaxInstructionCount = 1 << 20;

    /// <summary>
    /// The highest number of exception table entries of all copies together.
    /// </summary>
    const int MaxExceptionTableLength = 1 << 20;

    readonly JvmCode _source;
    readonly JvmCodeBuilder _result;

    /// <summary>
    /// The number of instructions with the end of the code, which has to be copied, too.
    /// </summary>
    readonly int _sourceCount;

    /// <summary>
    /// The instructions of each subroutine that returns, by the index of its first instruction.
    /// </summary>
    readonly Dictionary<int, SubroutineBody> _subroutines = [];

    /// <summary>
    /// The index in the source of each instruction of the result.
    /// </summary>
    readonly List<int> _sourceIndexes = [];

    /// <summary>
    /// The result in the order of the code. A copy is interrupted by those of the subroutines that it calls.
    /// </summary>
    readonly List<CopiedRange> _ranges = [];

    /// <summary>
    /// The copy that each jsr calls, by the index of the jsr in the result.
    /// </summary>
    readonly Dictionary<int, SubroutineCopy> _calls = [];

    /// <summary>
    /// A part of the result that comes from one copy.
    /// </summary>
    /// <param name="Copy"></param>
    /// <param name="Start"></param>
    /// <param name="End"></param>
    readonly record struct CopiedRange(SubroutineCopy Copy, int Start, int End);

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="result">Collects the code with all copies. Its previous content is discarded.</param>
    public SubroutineInliner(JvmCode source, JvmCodeBuilder result)
    {
        _source = source;
        _sourceCount = source.Count + 1;
        _result = result;
        _result.Clear();
        _result.HasSubroutines = true;
        _result.StoresIntoLocal0 = source.StoresIntoLocal0;
    }

    /// <summary>
    /// Creates the code with all copies.
    /// </summary>
    /// <returns></returns>
    public JvmCode Inline()
    {
        FindSubroutines();
        Arrange();

        foreach (var (copy, start, end) in _ranges)
            for (var i = start; i < end; i++)
            {
                var instruction = CopyInstruction(copy, i);
                if (instruction.IsBranch)
                    _result.AddBranch(instruction);
                else
                    _result.Add(instruction);
            }

        return _result.ToCode(CopyExceptionTable());
    }

    #region Subroutines

    /// <summary>
    /// Finds the subroutines that return, and the instructions that belong to them.
    /// </summary>
    void FindSubroutines()
    {
        var returning = ReturningSubroutineFinder.Find(_source);
        foreach (var entry in returning)
            _subroutines.Add(entry, FindBody(entry, returning));
    }

    /// <summary>
    /// Finds the instructions of a subroutine: those that can only be reached through its first instruction. What can also be reached
    /// otherwise, for example after a break in a finally block, belongs to the code around it.
    /// </summary>
    /// <param name="entry"></param>
    /// <param name="returning">The first instructions of all subroutines that return.</param>
    /// <returns></returns>
    SubroutineBody FindBody(int entry, HashSet<int> returning)
    {
        var fromEntry = new ReachableInstructions(_source, entry, target => !returning.Contains(target), returning.Contains);
        var fromElsewhere = new ReachableInstructions(_source, 0, target => target != entry, returning.Contains);
        return new(_source, i => fromEntry[i] && !fromElsewhere[i]);
    }

    /// <summary>
    /// Finds the instructions of the method that don't belong to a subroutine.
    /// </summary>
    /// <returns></returns>
    SubroutineBody FindMainBody()
    {
        var reachable = new ReachableInstructions(_source, 0, subroutineReturns: _subroutines.ContainsKey);
        return new(_source, i => i == _source.Count || reachable[i] && !IsInSubroutine(i));
    }

    /// <summary>
    /// Gets whether an instruction belongs to a subroutine that returns.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsInSubroutine(int index)
    {
        foreach (var body in _subroutines.Values)
            if (body.Contains(index))
                return true;

        return false;
    }

    #endregion

    #region Copies

    /// <summary>
    /// Decides where each instruction of each copy goes.
    /// </summary>
    void Arrange()
    {
        var unfinished = new Stack<SubroutineCopy>();
        unfinished.Push(new(null, FindMainBody()));

        while (unfinished.Count > 0)
        {
            var copy = unfinished.Peek();
            var start = _sourceIndexes.Count;
            var called = ArrangeUpToCall(copy);

            if (_sourceIndexes.Count > start)
                _ranges.Add(new(copy, start, _sourceIndexes.Count));

            if (called != null)
                unfinished.Push(called);
            else
                unfinished.Pop();
        }
    }

    /// <summary>
    /// Adds the next instructions of a copy up to the next call of a subroutine.
    /// </summary>
    /// <param name="copy"></param>
    /// <returns>The copy of the subroutine that is called, or <c>null</c> if all instructions have been added.</returns>
    SubroutineCopy? ArrangeUpToCall(SubroutineCopy copy)
    {
        while (copy.NextIndex < copy.Body.End)
        {
            var index = copy.NextIndex++;
            if (!copy.Body.Contains(index) && !copy.Body.FallsThroughTo(index))
                continue;

            var resultIndex = _sourceIndexes.Count;
            if (resultIndex >= MaxInstructionCount)
                throw new BytecodeVerificationException(_source[index].Offset, "Too many calls of subroutines inside each other");

            copy.SetResultIndex(index, resultIndex);
            _sourceIndexes.Add(index);

            // a subroutine that calls itself gets no copies without end. The analyzer refuses the call if it can be reached
            if (copy.Body.Contains(index) && _source[index].OpCode == OpCode.Jsr && _subroutines.TryGetValue(_source[index].BranchTarget, out var body) && !copy.IsIn(body))
                return _calls[resultIndex] = new(copy, body);
        }

        return null;
    }

    /// <summary>
    /// Copies an instruction. A branch leads to the same copy if possible, otherwise to one of those around it.
    /// </summary>
    /// <param name="copy"></param>
    /// <param name="resultIndex"></param>
    /// <returns></returns>
    JvmInstruction CopyInstruction(SubroutineCopy copy, int resultIndex)
    {
        var sourceIndex = _sourceIndexes[resultIndex];
        ref readonly var instruction = ref _source[sourceIndex];

        // the instruction before it falls through to code that doesn't belong to the subroutine
        if (!copy.Body.Contains(sourceIndex))
            return JvmInstruction.CreateBranch(OpCode.Goto, instruction.Offset, copy.Parent!.GetResultIndex(sourceIndex));

        if (_calls.TryGetValue(resultIndex, out var called))
            return JvmInstruction.CreateSubroutineCall(instruction.Offset, called.GetResultIndex(instruction.BranchTarget), copy.GetResultIndex(sourceIndex + 1));

        if (instruction.IsBranch)
            return instruction.WithBranchTarget(copy.GetResultIndex(instruction.BranchTarget));

        return instruction.IsSwitch ? CopySwitch(copy, instruction) : instruction;
    }

    /// <summary>
    /// Copies a switch with its cases.
    /// </summary>
    /// <param name="copy"></param>
    /// <param name="instruction"></param>
    /// <returns></returns>
    JvmInstruction CopySwitch(SubroutineCopy copy, in JvmInstruction instruction)
    {
        var firstTarget = _result.AddSwitchTarget(0, copy.GetResultIndex(_source.GetDefaultTarget(instruction)));
        foreach (var (key, target) in _source.GetSwitchCases(instruction))
            _result.AddSwitchTarget(key, copy.GetResultIndex(target));

        return JvmInstruction.CreateSwitch(instruction.Offset, firstTarget, instruction.SwitchCaseCount);
    }

    /// <summary>
    /// Copies the entries of the exception table for each range that they cover. An instruction of a subroutine is protected by what the
    /// table says about itself, not by what protects the jsr.
    /// </summary>
    /// <returns></returns>
    JvmExceptionTableEntry[] CopyExceptionTable()
    {
        var entries = new List<JvmExceptionTableEntry>();
        foreach (var (copy, start, end) in _ranges)
            foreach (var entry in _source.ExceptionTable)
            {
                var (first, last) = (start, end - 1);
                while (first <= last && _sourceIndexes[first] < entry.Start)
                    first++;

                while (first <= last && _sourceIndexes[last] >= entry.End)
                    last--;

                if (first > last)
                    continue;

                if (entries.Count == MaxExceptionTableLength)
                    throw new BytecodeVerificationException(default, "Too many exception handlers in copies of subroutines");

                entries.Add(new(first, last + 1, copy.GetResultIndex(entry.Handler), entry.CatchType));
            }

        return entries.ToArray();
    }

    #endregion

}
