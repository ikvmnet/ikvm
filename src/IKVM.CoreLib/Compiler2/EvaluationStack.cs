using System;

using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The evaluation stack of .NET where control flow paths meet.
/// </summary>
/// <remarks>
/// At some merge points it has to be empty, although there are values on the operand stack of the Java code. So these values have to get there in
/// CIL variables. This holds at both ends of a try block (ECMA-335 I.12.4.2), for an exception handler, because the exception comes out of the catch
/// block in a variable, and for an instruction that only branches backwards lead to (ECMA-335 III.1.7.5). It is also done if any branch
/// backwards leads there, and if one of the values can't be used, because its type depends on the path then.
/// </remarks>
static class EvaluationStack
{

    /// <summary>
    /// The number of merge points below which working memory is allocated with stackalloc.
    /// </summary>
    const int StackallocThreshold = 256;

    /// <summary>
    /// Finds the merge points of a method at which the evaluation stack has to be empty.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="mergePoints"></param>
    /// <param name="blocks"></param>
    /// <returns>Whether it has to be, by the number of the merge point. The array is empty if there is no value on the operand stack at any merge
    /// point.</returns>
    public static bool[] FindEmptyMergePoints(JvmCode code, ReadOnlySpan<InstructionState> states, ReadOnlySpan<MergePoint> mergePoints, TryBlockTree blocks)
    {
        if (!HasStackAtMergePoint(mergePoints))
            return [];

        // whether something further up in the same try block leads to each merge point
        Span<bool> isReachedFromAbove = mergePoints.Length < StackallocThreshold ? stackalloc bool[StackallocThreshold] : new bool[mergePoints.Length + 1];
        var requiresEmptyStack = new bool[mergePoints.Length + 1];
        for (var i = 0; i < code.Count; i++)
        {
            if (!states[i].IsReachable || states[i].OutgoingStackTop == 0)
                continue;

            foreach (var target in code.GetBranchTargets(i))
                FollowPath(i, target, states, blocks, requiresEmptyStack, isReachedFromAbove);

            if (states[i + 1].MergePointNumber != MergePoint.None && code[i].CanFallThrough)
                FollowPath(i, i + 1, states, blocks, requiresEmptyStack, isReachedFromAbove);
        }

        foreach (ref readonly var mergePoint in mergePoints)
            if (mergePoint.HasUnusableStackValue || !isReachedFromAbove[mergePoint.Number] || blocks.IsBorder(mergePoint.InstructionIndex))
                requiresEmptyStack[mergePoint.Number] = true;

        foreach (ref readonly var entry in code.ExceptionTable)
            if (states[entry.Handler].MergePointNumber != MergePoint.None)
                requiresEmptyStack[states[entry.Handler].MergePointNumber] = true;

        return requiresEmptyStack;
    }

    /// <summary>
    /// Gets whether there is a value on the operand stack at one of the merge points.
    /// </summary>
    /// <param name="mergePoints"></param>
    /// <returns></returns>
    static bool HasStackAtMergePoint(ReadOnlySpan<MergePoint> mergePoints)
    {
        foreach (ref readonly var mergePoint in mergePoints)
            if (mergePoint.StackCount > 0)
                return true;

        return false;
    }

    /// <summary>
    /// Notes how one instruction leads to another one with values on the stack.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <param name="states"></param>
    /// <param name="blocks"></param>
    /// <param name="requiresEmptyStack"></param>
    /// <param name="isReachedFromAbove"></param>
    static void FollowPath(int source, int target, ReadOnlySpan<InstructionState> states, TryBlockTree blocks, bool[] requiresEmptyStack, Span<bool> isReachedFromAbove)
    {
        var mergePoint = states[target].MergePointNumber;
        if (mergePoint == MergePoint.None)
            return;

        if (target > source && blocks.GetBlock(source) == blocks.GetBlock(target))
            isReachedFromAbove[mergePoint] = true;
        else
            requiresEmptyStack[mergePoint] = true;
    }

}
