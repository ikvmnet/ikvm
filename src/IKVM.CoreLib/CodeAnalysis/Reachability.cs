using System;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Finds the instructions of a method that can be executed.
/// </summary>
static class Reachability
{

    /// <summary>
    /// How many instructions a method may have so that what is only needed for the search is on the stack.
    /// </summary>
    const int MaxStackCount = 256;

    /// <summary>
    /// Finds the instructions that can be executed after one of them.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="start">The index of the instruction that is executed first.</param>
    /// <param name="isReachable">Receives for each instruction whether it can be executed, also for the end of the code. Everything has to be
    /// <c>false</c> before.</param>
    /// <param name="returningSubroutines">For each instruction whether it begins a subroutine that returns. If it is empty, none does. The instruction
    /// after the call of such a subroutine can be executed.</param>
    /// <param name="skippedSubroutines">For each instruction whether it begins a subroutine that doesn't count when it is called. If it is empty, all of
    /// them count.</param>
    public static void Find(JvmCode code, int start, Span<bool> isReachable, ReadOnlySpan<bool> returningSubroutines = default, ReadOnlySpan<bool> skippedSubroutines = default)
    {
        // the instructions that can be executed, but haven't been looked at yet. Each of them is only added once
        var pending = isReachable.Length <= MaxStackCount ? stackalloc int[MaxStackCount] : new int[isReachable.Length];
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

                if (isCall && !skippedSubroutines.IsEmpty && skippedSubroutines[instruction.BranchTarget])
                    continue;

                foreach (var target in code.GetBranchTargets(index))
                    Reach(target, isReachable, pending, ref count);
            }

            // a handler can be executed as soon as one of the instructions that it protects can, and may lead to instructions that others protect
            foreach (var entry in code.ExceptionTable)
                if (!isReachable[entry.Handler] && isReachable.Slice(entry.Start, entry.End - entry.Start).IndexOf(true) >= 0)
                    Reach(entry.Handler, isReachable, pending, ref count);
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
