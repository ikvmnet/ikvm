using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Finds the merge points at which the evaluation stack has to be empty, although there are values on the operand stack of the Java code. So
/// these values have to get there in CIL variables.
/// </summary>
/// <remarks>
/// This holds at both ends of a try block (ECMA-335 I.12.4.2), for an exception handler, because the exception comes out of the catch
/// block in a variable, and for an instruction that only branches backwards lead to (ECMA-335 III.1.7.5). It is also done if any branch
/// backwards leads there, and if one of the values can't be used, because its type depends on the path then.
/// </remarks>
static class EmptyStackFinder
{

    /// <summary>
    /// Finds out at which merge points of a method the evaluation stack has to be empty.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="blocks"></param>
    /// <returns>Whether it has to be, by the number of the merge point. The array is empty if there is no value on the operand stack at any merge
    /// point.</returns>
    public static bool[] Find(MethodAnalysis analysis, TryBlockTree blocks)
    {
        if (!HasStackAtMergePoint(analysis))
            return [];

        var mustBeEmpty = new bool[analysis.MergePoints.Length];

        // whether something further up in the same try block leads to each merge point with values on the stack
        var isReachedFromAbove = new bool[analysis.MergePoints.Length];
        for (var i = 0; i < analysis.Code.Count; i++)
        {
            if (!analysis[i].IsReachable || analysis[i].OutgoingStackNode == 0)
                continue;

            foreach (var target in analysis.Code.GetBranchTargets(i))
                followPath(i, target);

            if (analysis.Code[i].CanFallThrough)
                followPath(i, i + 1);
        }

        foreach (var mergePoint in analysis.MergePoints)
            if (mergePoint.HasUnusableStackValue || !isReachedFromAbove[mergePoint.Number] || blocks.IsBorder(mergePoint.InstructionIndex))
                mustBeEmpty[mergePoint.Number] = true;

        foreach (var entry in analysis.Code.ExceptionTable)
            if (analysis[entry.Handler].MergePoint is { } handler)
                mustBeEmpty[handler.Number] = true;

        return mustBeEmpty;

        void followPath(int source, int target)
        {
            if (analysis[target].MergePoint is not { } mergePoint)
                return;

            if (target > source && blocks.GetBlock(source) == blocks.GetBlock(target))
                isReachedFromAbove[mergePoint.Number] = true;
            else
                mustBeEmpty[mergePoint.Number] = true;
        }
    }

    /// <summary>
    /// Gets whether there is a value on the operand stack at one of the merge points.
    /// </summary>
    /// <param name="analysis"></param>
    /// <returns></returns>
    static bool HasStackAtMergePoint(MethodAnalysis analysis)
    {
        foreach (var mergePoint in analysis.MergePoints)
            if (mergePoint.StackCount > 0)
                return true;

        return false;
    }

}
