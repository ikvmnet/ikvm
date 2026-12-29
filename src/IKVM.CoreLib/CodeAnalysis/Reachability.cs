using System;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Finds the instructions of a method that can be executed.
/// </summary>
static class Reachability
{

    /// <summary>
    /// The number of instructions up to which working memory is allocated with stackalloc.
    /// </summary>
    const int StackallocThreshold = 256;

    /// <summary>
    /// The highest number of steps that all searches for one method may take together. With handlers that lead to each other a class file could be made
    /// so that they take hours. 3,000 finally blocks as subroutines, which nearly fill a method, need a third of this.
    /// </summary>
    const long MaxStepCount = 1L << 32;

    /// <summary>
    /// How many steps it counts to look at an entry of the exception table. Each instruction that the entry protects is one more, if it is looked at.
    /// </summary>
    const int EntryStepCount = 32;

    /// <summary>
    /// Stands for no subroutine.
    /// </summary>
    const int NoSubroutine = -1;

    /// <summary>
    /// Finds the instructions that can be executed after one of them.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="start">The index of the instruction that is executed first.</param>
    /// <param name="isReachable">Receives for each instruction whether it can be executed, also for the end of the code. Everything has to be
    /// <c>false</c> before.</param>
    /// <param name="stepCount">The number of steps that all searches for the method have taken so far. It begins with 0.</param>
    /// <param name="returningSubroutines">For each instruction whether it begins a subroutine that returns. If it is empty, none does. The instruction
    /// after the call of such a subroutine can be executed.</param>
    /// <param name="skippedSubroutine">The index of the first instruction of a subroutine that is not entered where it is called, or
    /// <see cref="NoSubroutine"/>.</param>
    /// <exception cref="BytecodeVerificationException">The searches would take too long.</exception>
    public static void Find(JvmCode code, int start, Span<bool> isReachable, ref long stepCount, ReadOnlySpan<bool> returningSubroutines = default, int skippedSubroutine = NoSubroutine)
    {
        // the instructions that can be executed, but haven't been looked at yet. Each of them is only added once
        var pending = isReachable.Length <= StackallocThreshold ? stackalloc int[StackallocThreshold] : new int[isReachable.Length];
        var count = 0;
        Reach(start, isReachable, pending, ref count);
        while (count > 0)
        {
            while (count > 0)
            {
                var index = pending[--count];
                ref readonly var instruction = ref code[index];
                var isCall = instruction.OpCode == OpCode.Jsr;
                if (instruction.CanFallThrough || isCall && !returningSubroutines.IsEmpty && returningSubroutines[instruction.BranchTarget])
                    Reach(index + 1, isReachable, pending, ref count);

                if (isCall && instruction.BranchTarget == skippedSubroutine)
                    continue;

                foreach (var target in code.GetBranchTargets(index))
                    Reach(target, isReachable, pending, ref count);
            }

            // a handler can be executed as soon as one of the instructions that it protects can, and may lead to instructions that others protect
            stepCount += (long)EntryStepCount * code.ExceptionTable.Length;
            foreach (var entry in code.ExceptionTable)
            {
                if (isReachable[entry.Handler])
                    continue;

                var length = entry.End - entry.Start;
                stepCount += length;
                if (stepCount > MaxStepCount)
                    throw new BytecodeVerificationException("Too many exception handlers that lead to each other");

                if (isReachable.Slice(entry.Start, length).IndexOf(true) >= 0)
                    Reach(entry.Handler, isReachable, pending, ref count);
            }
        }
    }

    /// <summary>
    /// Notes that an instruction can be executed.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="isReachable"></param>
    /// <param name="pending"></param>
    /// <param name="count">The number of instructions in <paramref name="pending"/>.</param>
    static void Reach(int index, Span<bool> isReachable, Span<int> pending, ref int count)
    {
        if (isReachable[index])
            return;

        isReachable[index] = true;
        pending[count++] = index;
    }

}
