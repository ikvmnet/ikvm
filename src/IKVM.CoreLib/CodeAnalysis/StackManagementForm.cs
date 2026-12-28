using System;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// A form of an instruction that only rearranges the values on the operand stack, such as dup_x1. Many of these instructions have several
/// forms, because a long or a double counts as two (JVMS 6.5).
/// </summary>
/// <param name="OpCode"></param>
/// <param name="Popped">The size of each value that is popped. The last one is on top of the stack.</param>
/// <param name="Pushed">
/// The values that are pushed, each named by how many of the popped ones were above it. The last one is on top of the stack afterwards.
/// </param>
sealed record class StackManagementForm(OpCode OpCode, int[] Popped, int[] Pushed)
{

    /// <summary>
    /// The highest number of values that a form pops.
    /// </summary>
    public const int MaxValueCount = 4;

    static readonly StackManagementForm[] s_forms =
    [
        new(OpCode.Pop, [1], []),
        new(OpCode.Pop2, [1, 1], []),
        new(OpCode.Pop2, [2], []),
        new(OpCode.Dup, [1], [0, 0]),
        new(OpCode.DupX1, [1, 1], [0, 1, 0]),
        new(OpCode.DupX2, [1, 1, 1], [0, 2, 1, 0]),
        new(OpCode.DupX2, [2, 1], [0, 1, 0]),
        new(OpCode.Dup2, [1, 1], [1, 0, 1, 0]),
        new(OpCode.Dup2, [2], [0, 0]),
        new(OpCode.Dup2X1, [1, 1, 1], [1, 0, 2, 1, 0]),
        new(OpCode.Dup2X1, [1, 2], [0, 1, 0]),
        new(OpCode.Dup2X2, [1, 1, 1, 1], [1, 0, 3, 2, 1, 0]),
        new(OpCode.Dup2X2, [2, 1, 1], [1, 0, 2, 1, 0]),
        new(OpCode.Dup2X2, [1, 1, 2], [0, 2, 1, 0]),
        new(OpCode.Dup2X2, [2, 2], [0, 1, 0]),
        new(OpCode.Swap, [1, 1], [0, 1]),
    ];

    /// <summary>
    /// Finds the form that fits the values on the stack. Returns <c>null</c> if there is none: there are too few values, one of them can't
    /// be used, or a long or a double would be split.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="sizes">
    /// The size of each of the topmost <see cref="MaxValueCount"/> values, beginning with the topmost one. It is 0 if there is no value, or if it
    /// can't be used.
    /// </param>
    /// <returns></returns>
    public static StackManagementForm? Find(OpCode opCode, ReadOnlySpan<int> sizes)
    {
        foreach (var form in s_forms)
            if (form.OpCode == opCode && form.Fits(sizes))
                return form;

        return null;
    }

    /// <summary>
    /// Gets whether the form fits the values on the stack.
    /// </summary>
    /// <param name="sizes"></param>
    /// <returns></returns>
    bool Fits(ReadOnlySpan<int> sizes)
    {
        for (var i = 0; i < Popped.Length; i++)
            if (sizes[i] != Popped[Popped.Length - 1 - i])
                return false;

        return true;
    }

}
