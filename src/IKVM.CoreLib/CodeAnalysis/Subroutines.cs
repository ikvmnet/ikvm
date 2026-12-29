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
sealed class Subroutines
{

    /// <summary>
    /// The highest number of instructions of all copies together. Subroutines that call each other multiply.
    /// </summary>
    const int MaxInstructionCount = 1 << 20;

    /// <summary>
    /// The highest number of exception table entries of all copies together.
    /// </summary>
    const int MaxExceptionTableLength = 1 << 20;

    /// <summary>
    /// The highest number of switch targets of all copies together.
    /// </summary>
    const int MaxSwitchTargetCount = 1 << 24;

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
    Subroutines(JvmCode source, JvmCodeBuilder result)
    {
        _source = source;
        _sourceCount = source.Count + 1;
        _result = result;
        _result.Clear();
        _result.HasSubroutines = true;
        _result.StoresIntoLocal0 = source.StoresIntoLocal0;
    }

    /// <summary>
    /// Gets the code in which every call of a subroutine has a copy of its own.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="builder">Is used for the new code. Its previous content is discarded.</param>
    /// <returns></returns>
    /// <exception cref="BytecodeVerificationException">There would be too many copies.</exception>
    public static JvmCode Inline(JvmCode code, JvmCodeBuilder builder) => new Subroutines(code, builder).Inline();

    /// <summary>
    /// Creates the code with all copies.
    /// </summary>
    /// <returns></returns>
    JvmCode Inline()
    {
        Arrange(FindBodies());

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
    /// Finds the subroutines that return, and the instructions that belong to them and to the code around them.
    /// </summary>
    /// <returns>The instructions around all subroutines.</returns>
    SubroutineBody FindBodies()
    {
        var returning = ReturningSubroutines.Find(_source);
        var mainBody = new bool[_sourceCount];
        var stepCount = 0L;
        Reachability.Find(_source, start: 0, mainBody, ref stepCount, returning);
        mainBody[_source.Count] = true;

        for (var i = 0; i < returning.Length; i++)
        {
            if (!returning[i])
                continue;

            var body = FindBody(i, returning, ref stepCount);
            _subroutines.Add(i, new(_source, body));
            for (var j = 0; j < body.Length; j++)
                mainBody[j] &= !body[j] || j == _source.Count;
        }

        return new(_source, mainBody);
    }

    /// <summary>
    /// Finds the instructions of a subroutine: those that can only be reached through its first instruction. What can also be reached
    /// otherwise, for example after a break in a finally block, belongs to the code around it.
    /// </summary>
    /// <param name="entry">The index of its first instruction.</param>
    /// <param name="returning">For each instruction whether it begins a subroutine that returns.</param>
    /// <param name="stepCount">See <see cref="Reachability.Find"/>.</param>
    /// <returns>For each instruction whether it belongs to the subroutine.</returns>
    bool[] FindBody(int entry, bool[] returning, ref long stepCount)
    {
        // the subroutines that it calls have their own instructions
        var body = new bool[_sourceCount];
        Reachability.Find(_source, entry, body, ref stepCount, returning, skippedSubroutines: returning);

        var thisSubroutine = new bool[_sourceCount];
        thisSubroutine[entry] = true;
        var elsewhere = new bool[_sourceCount];
        Reachability.Find(_source, start: 0, elsewhere, ref stepCount, returning, skippedSubroutines: thisSubroutine);

        for (var i = 0; i < body.Length; i++)
            body[i] &= !elsewhere[i];

        return body;
    }

    #endregion

    #region Copies

    /// <summary>
    /// Decides where each instruction of each copy goes.
    /// </summary>
    /// <param name="mainBody">The instructions around all subroutines.</param>
    void Arrange(SubroutineBody mainBody)
    {
        var unfinished = new Stack<SubroutineCopy>();
        unfinished.Push(new(null, mainBody));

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
        if (firstTarget + instruction.SwitchCaseCount >= MaxSwitchTargetCount)
            throw new BytecodeVerificationException(instruction.Offset, "Too many switch cases in copies of subroutines");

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
