using System;
using System.Collections.Generic;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The subroutines in the code of a method. For the steps after the decoder, every call of a subroutine gets a copy of the subroutine.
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
static class Subroutines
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

    /// <summary>
    /// Which instructions belong to which subroutine.
    /// </summary>
    /// <param name="Main">The instructions around all subroutines.</param>
    /// <param name="Subroutines">The instructions of each subroutine that returns, by the index of its first instruction.</param>
    readonly record struct SubroutineBodies(SubroutineBody Main, Dictionary<int, SubroutineBody> Subroutines);

    /// <summary>
    /// Where each instruction of each copy goes.
    /// </summary>
    /// <param name="SourceIndexes">The index in the original code of each instruction of the new one.</param>
    /// <param name="Ranges">The new code in its order. A copy is interrupted by those of the subroutines that it calls.</param>
    /// <param name="Calls">The copy that each jsr calls, by the index of the jsr in the new code.</param>
    readonly record struct SubroutineCopies(List<int> SourceIndexes, List<CopiedRange> Ranges, Dictionary<int, SubroutineCopy> Calls);

    /// <summary>
    /// A part of the new code that comes from one copy.
    /// </summary>
    /// <param name="Copy"></param>
    /// <param name="Start"></param>
    /// <param name="End"></param>
    readonly record struct CopiedRange(SubroutineCopy Copy, int Start, int End);

    /// <summary>
    /// Gets the code in which every call of a subroutine has a copy of its own.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="builder">Is used for the new code. Its previous content is discarded.</param>
    /// <returns></returns>
    /// <exception cref="BytecodeVerificationException">There would be too many copies.</exception>
    public static JvmCode Inline(JvmCode code, JvmCodeBuilder builder)
    {
        var bodies = FindBodies(code);
        var copies = ArrangeCopies(code, bodies);
        return WriteCopies(code, copies, builder);
    }

    #region Bodies

    /// <summary>
    /// Finds the subroutines that return, and the instructions that belong to them and to the code around them.
    /// </summary>
    /// <remarks>
    /// An instruction belongs to a subroutine if it can't be reached without calling it, and to the innermost one if there are several. What can also be
    /// reached otherwise, for example after a break in a finally block, belongs to the code around it.
    /// </remarks>
    /// <param name="code"></param>
    /// <returns></returns>
    static SubroutineBodies FindBodies(JvmCode code)
    {
        var returning = ReturningSubroutines.Find(code);
        var isReached = new bool[code.Count + 1];
        var stepCount = 0L;
        Reachability.Find(code, start: 0, isReached, ref stepCount, returning);

        var owners = new int[code.Count + 1];
        for (var i = 0; i < code.Count; i++)
            owners[i] = isReached[i] ? SubroutineBody.Main : SubroutineBody.Unreachable;

        // the end of the code counts, too, because it has to be copied
        owners[code.Count] = SubroutineBody.Main;

        for (var entry = 0; entry < returning.Length; entry++)
        {
            if (!returning[entry])
                continue;

            // without calling this one
            Array.Clear(isReached, 0, isReached.Length);
            Reachability.Find(code, start: 0, isReached, ref stepCount, returning, skippedSubroutine: entry);
            for (var i = 0; i < code.Count; i++)
                if (!isReached[i] && (owners[i] == SubroutineBody.Main || owners[i] >= 0 && isReached[owners[i]]))
                    owners[i] = entry;
        }

        var subroutines = new Dictionary<int, SubroutineBody>();
        for (var entry = 0; entry < returning.Length; entry++)
            if (returning[entry])
                subroutines.Add(entry, new(code, owners, entry));

        return new(new(code, owners, SubroutineBody.Main), subroutines);
    }

    #endregion

    #region Order of the copies

    /// <summary>
    /// Decides where each instruction of each copy goes.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="bodies"></param>
    /// <returns></returns>
    static SubroutineCopies ArrangeCopies(JvmCode code, SubroutineBodies bodies)
    {
        var copies = new SubroutineCopies([], [], []);
        var unfinished = new Stack<SubroutineCopy>();
        unfinished.Push(new(null, bodies.Main));

        while (unfinished.Count > 0)
        {
            var copy = unfinished.Peek();
            var start = copies.SourceIndexes.Count;
            var called = ArrangeUpToCall(code, bodies, copies, copy);

            if (copies.SourceIndexes.Count > start)
                copies.Ranges.Add(new(copy, start, copies.SourceIndexes.Count));

            if (called != null)
                unfinished.Push(called);
            else
                unfinished.Pop();
        }

        return copies;
    }

    /// <summary>
    /// Adds the next instructions of a copy up to the next call of a subroutine.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="bodies"></param>
    /// <param name="copies">Receives the instructions.</param>
    /// <param name="copy"></param>
    /// <returns>The copy of the subroutine that is called, or <c>null</c> if all instructions have been added.</returns>
    static SubroutineCopy? ArrangeUpToCall(JvmCode code, SubroutineBodies bodies, SubroutineCopies copies, SubroutineCopy copy)
    {
        while (copy.NextIndex < copy.Body.End)
        {
            var index = copy.NextIndex++;
            if (!copy.Body.Contains(index) && !copy.Body.FallsThroughTo(index))
                continue;

            var resultIndex = copies.SourceIndexes.Count;
            if (resultIndex >= MaxInstructionCount)
                throw new BytecodeVerificationException(code[index].Offset, "Too many calls of subroutines inside each other");

            copy.SetResultIndex(index, resultIndex);
            copies.SourceIndexes.Add(index);

            // a subroutine that calls itself gets no copies without end. The analyzer refuses the call if it can be reached
            if (copy.Body.Contains(index) && code[index].OpCode == OpCode.Jsr && bodies.Subroutines.TryGetValue(code[index].BranchTarget, out var body) && !copy.IsIn(body))
                return copies.Calls[resultIndex] = new(copy, body);
        }

        return null;
    }

    #endregion

    #region Instructions of the copies

    /// <summary>
    /// Creates the code with all copies.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="copies"></param>
    /// <param name="builder"></param>
    /// <returns></returns>
    static JvmCode WriteCopies(JvmCode code, SubroutineCopies copies, JvmCodeBuilder builder)
    {
        builder.Clear(capacity: copies.SourceIndexes.Count);
        builder.HasSubroutines = true;
        builder.StoresIntoLocal0 = code.StoresIntoLocal0;
        foreach (var (copy, start, end) in copies.Ranges)
            for (var i = start; i < end; i++)
            {
                var instruction = CopyInstruction(code, copies, copy, i, builder);
                if (instruction.IsBranch)
                    builder.AddBranch(instruction);
                else
                    builder.Add(instruction);
            }

        return builder.ToCode(CopyExceptionTable(code, copies));
    }

    /// <summary>
    /// Copies an instruction. A branch leads to the same copy if possible, otherwise to one of those around it.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="copies"></param>
    /// <param name="copy"></param>
    /// <param name="resultIndex"></param>
    /// <param name="builder">Receives the targets of a switch.</param>
    /// <returns></returns>
    static JvmInstruction CopyInstruction(JvmCode code, SubroutineCopies copies, SubroutineCopy copy, int resultIndex, JvmCodeBuilder builder)
    {
        var sourceIndex = copies.SourceIndexes[resultIndex];
        ref readonly var instruction = ref code[sourceIndex];

        // the instruction before it falls through to code that doesn't belong to the subroutine
        if (!copy.Body.Contains(sourceIndex))
            return JvmInstruction.CreateBranch(OpCode.Goto, instruction.Offset, copy.Parent!.GetResultIndex(sourceIndex));

        if (copies.Calls.TryGetValue(resultIndex, out var called))
            return JvmInstruction.CreateSubroutineCall(instruction.Offset, called.GetResultIndex(instruction.BranchTarget), copy.GetResultIndex(sourceIndex + 1));

        if (instruction.IsBranch)
            return instruction.WithBranchTarget(copy.GetResultIndex(instruction.BranchTarget));

        return instruction.IsSwitch ? CopySwitch(code, copy, instruction, builder) : instruction;
    }

    /// <summary>
    /// Copies a switch with its cases.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="copy"></param>
    /// <param name="instruction"></param>
    /// <param name="builder">Receives the targets.</param>
    /// <returns></returns>
    static JvmInstruction CopySwitch(JvmCode code, SubroutineCopy copy, in JvmInstruction instruction, JvmCodeBuilder builder)
    {
        var firstTarget = builder.AddSwitchTarget(0, copy.GetResultIndex(code.GetDefaultTarget(instruction)));
        if (firstTarget + instruction.SwitchCaseCount >= MaxSwitchTargetCount)
            throw new BytecodeVerificationException(instruction.Offset, "Too many switch cases in copies of subroutines");

        foreach (var (key, target) in code.GetSwitchCases(instruction))
            builder.AddSwitchTarget(key, copy.GetResultIndex(target));

        return JvmInstruction.CreateSwitch(instruction.Offset, firstTarget, instruction.SwitchCaseCount);
    }

    /// <summary>
    /// Copies the entries of the exception table for the ranges that they cover. An instruction of a subroutine is protected by what the table says about
    /// itself, not by what protects the jsr.
    /// </summary>
    /// <remarks>
    /// The entries that cover an instruction keep their order, because the first one that fits counts. If an entry covers ranges that follow each other, it
    /// stays a single one. Otherwise a try block would be split wherever it contains a call of a subroutine.
    /// </remarks>
    /// <param name="code"></param>
    /// <param name="copies"></param>
    /// <returns></returns>
    static JvmExceptionTableEntry[] CopyExceptionTable(JvmCode code, SubroutineCopies copies)
    {
        var entries = new List<JvmExceptionTableEntry>();
        foreach (var entry in code.ExceptionTable)
            foreach (var (copy, start, end) in copies.Ranges)
            {
                var (first, last) = (start, end - 1);
                while (first <= last && copies.SourceIndexes[first] < entry.Start)
                    first++;

                while (first <= last && copies.SourceIndexes[last] >= entry.End)
                    last--;

                if (first > last)
                    continue;

                var newEntry = new JvmExceptionTableEntry(first, last + 1, copy.GetResultIndex(entry.Handler), entry.CatchType);
                if (entries.Count > 0 && entries[entries.Count - 1].End == first && entries[entries.Count - 1].HasSameHandlerAs(newEntry))
                {
                    entries[entries.Count - 1] = entries[entries.Count - 1] with { End = newEntry.End };
                    continue;
                }

                if (entries.Count == MaxExceptionTableLength)
                    throw new BytecodeVerificationException("Too many exception handlers in copies of subroutines");

                entries.Add(newEntry);
            }

        return entries.ToArray();
    }

    #endregion

}
