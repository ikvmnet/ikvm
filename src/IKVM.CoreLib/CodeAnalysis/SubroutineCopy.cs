using System.Collections.Generic;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// A copy of a subroutine that <see cref="SubroutineInliner"/> makes, or the code around all subroutines.
/// </summary>
sealed class SubroutineCopy
{

    /// <summary>
    /// The index of each instruction in the result, by its index in the source.
    /// </summary>
    readonly Dictionary<int, int> _resultIndexes = [];

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="parent"></param>
    /// <param name="body"></param>
    public SubroutineCopy(SubroutineCopy? parent, SubroutineBody body)
    {
        Parent = parent;
        Body = body;
        NextIndex = body.Start;
    }

    /// <summary>
    /// Gets the copy whose jsr calls the subroutine, or <c>null</c> for the code around all subroutines.
    /// </summary>
    public SubroutineCopy? Parent { get; }

    /// <summary>
    /// Gets the instructions of the subroutine.
    /// </summary>
    public SubroutineBody Body { get; }

    /// <summary>
    /// Gets or sets the index in the source of the instruction that has to be copied next.
    /// </summary>
    public int NextIndex { get; set; }

    /// <summary>
    /// Gets whether this is a copy of the given subroutine, or has been called from one, directly or through others.
    /// </summary>
    /// <param name="body"></param>
    /// <returns></returns>
    public bool IsIn(SubroutineBody body)
    {
        for (var copy = this; copy != null; copy = copy.Parent)
            if (copy.Body == body)
                return true;

        return false;
    }

    /// <summary>
    /// Sets where an instruction has been copied to.
    /// </summary>
    /// <param name="sourceIndex"></param>
    /// <param name="resultIndex"></param>
    public void SetResultIndex(int sourceIndex, int resultIndex) => _resultIndexes.Add(sourceIndex, resultIndex);

    /// <summary>
    /// Gets where a branch in this copy leads to: to the same copy if the target belongs to the subroutine, otherwise further out.
    /// </summary>
    /// <param name="sourceIndex">The index of the target in the source.</param>
    /// <returns></returns>
    public int GetResultIndex(int sourceIndex)
    {
        var copy = this;
        while (!copy.Body.Contains(sourceIndex) && copy.Parent != null)
            copy = copy.Parent;

        return copy._resultIndexes[sourceIndex];
    }

}
