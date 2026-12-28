using System.Collections.Generic;

using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The order in which a method is written, with its try blocks.
/// </summary>
/// <remarks>
/// The object is used again for the next method.
/// </remarks>
sealed class MethodLayout
{

    /// <summary>
    /// For each merge point whether it gets the operand stack in CIL variables. The array is empty if none of them does.
    /// </summary>
    bool[] _passesStackInVariables = [];

    /// <summary>
    /// Gets what has to be written, one after the other.
    /// </summary>
    public List<LayoutItem> Items { get; } = [];

    /// <summary>
    /// Gets or sets the try blocks.
    /// </summary>
    public TryBlockTree Blocks { get; set; } = TryBlockTree.Empty;

    /// <summary>
    /// Gets the instructions that load a lock which a finally handler releases. They are left out together with the monitorexit after them.
    /// </summary>
    public HashSet<int> RemovedReleases { get; } = [];

    /// <summary>
    /// Prepares for another method. The results for the previous one are discarded.
    /// </summary>
    public void Clear()
    {
        Items.Clear();
        Blocks = TryBlockTree.Empty;
        RemovedReleases.Clear();
        _passesStackInVariables = [];
    }

    /// <summary>
    /// Gets whether the evaluation stack has to be empty at a merge point, so that the values of the operand stack get there in CIL variables.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public bool PassesStackInVariables(MergePoint mergePoint) => mergePoint.Number < _passesStackInVariables.Length && _passesStackInVariables[mergePoint.Number];

    /// <summary>
    /// Sets for each merge point whether the evaluation stack has to be empty there.
    /// </summary>
    /// <param name="values">The values by the number of the merge point, or an empty array if they are all <c>false</c>.</param>
    public void SetPassesStackInVariables(bool[] values) => _passesStackInVariables = values;

}
