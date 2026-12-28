using System;
using System.Collections.Generic;

using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The order in which the instructions of a method are written, and where its try blocks begin and end.
/// </summary>
/// <remarks>
/// The order is that of the Java code, with one exception: in .NET a handler has to stand directly after its try block. For a catch handler a
/// few instructions are enough that hand the exception over. The instructions of a fault handler are copied after every block that needs
/// them, and left out at their own place.
/// </remarks>
sealed class MethodLayout
{

    /// <summary>
    /// How often the try blocks may be created again because a handler can't become a fault handler. After that there are no fault handlers.
    /// </summary>
    const int MaxRounds = 100;

    /// <summary>
    /// The instructions that load a lock which a finally handler releases.
    /// </summary>
    readonly HashSet<int>? _removedReleases;

    /// <summary>
    /// For each merge point whether it gets the operand stack in CIL variables. The array is empty if none of them does.
    /// </summary>
    readonly bool[] _passesStackInVariables;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="items"></param>
    /// <param name="blocks"></param>
    /// <param name="removedReleases"></param>
    /// <param name="passesStackInVariables"></param>
    MethodLayout(LayoutItem[] items, TryBlockTree blocks, HashSet<int>? removedReleases, bool[] passesStackInVariables)
    {
        Items = items;
        Blocks = blocks;
        _removedReleases = removedReleases;
        _passesStackInVariables = passesStackInVariables;
    }

    /// <summary>
    /// Creates the layout of a method.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="loadCounts">How many instructions load each CIL variable, by its number.</param>
    /// <returns></returns>
    /// <exception cref="BytecodeVerificationException">The method would need too many try blocks.</exception>
    public static MethodLayout Create(MethodAnalysis analysis, ReadOnlySpan<int> loadCounts)
    {
        var code = analysis.Code;
        ReadOnlySpan<InstructionState> states = analysis.States.AsSpan();
        if (code.ExceptionTable.Length > 0)
            return Create(code, states, analysis.MergePoints, loadCounts);

        return new([new(LayoutItemKind.Instructions, 0, code.Count)], TryBlockTree.Empty, removedReleases: null, EvaluationStack.FindEmptyMergePoints(code, states, analysis.MergePoints, TryBlockTree.Empty));
    }

    /// <summary>
    /// Creates the layout of a method with exception handlers. Those that only clean up become fault handlers, unless their copies get too
    /// large.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="mergePoints"></param>
    /// <param name="loadCounts"></param>
    /// <returns></returns>
    static MethodLayout Create(JvmCode code, ReadOnlySpan<InstructionState> states, ReadOnlySpan<MergePoint> mergePoints, ReadOnlySpan<int> loadCounts)
    {
        var branches = TryBlocks.FindBranches(code, states);
        var faultHandlers = FaultHandlers.FindCandidates(code, states, branches);

        // which handlers are suitable depends on the try blocks, and where those end depends on the handlers
        var blocks = TryBlocks.Create(code, states, branches, faultHandlers);
        for (var i = 0; FaultHandlers.RemoveUnsuitable(faultHandlers, code, states, loadCounts, branches, blocks); i++)
        {
            if (i == MaxRounds)
                faultHandlers.Clear();

            blocks = TryBlocks.Create(code, states, branches, faultHandlers);
        }

        var removedReleases = new HashSet<int>();
        if (LayoutItems.TryCreate(code, states, blocks, faultHandlers, removedReleases) is not { } items)
        {
            // without fault handlers every instruction is only written once
            faultHandlers.Clear();
            removedReleases.Clear();
            blocks = TryBlocks.Create(code, states, branches, faultHandlers);
            items = LayoutItems.TryCreate(code, states, blocks, faultHandlers, removedReleases)!;
        }

        return new(items, blocks, removedReleases, EvaluationStack.FindEmptyMergePoints(code, states, mergePoints, blocks));
    }

    /// <summary>
    /// Gets what has to be written, one after the other.
    /// </summary>
    public LayoutItem[] Items { get; }

    /// <summary>
    /// Gets the try blocks.
    /// </summary>
    public TryBlockTree Blocks { get; }

    /// <summary>
    /// Gets whether an instruction and the monitorexit after it are left out, because a finally handler releases the lock.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool IsRemovedRelease(int index) => _removedReleases != null && _removedReleases.Contains(index);

    /// <summary>
    /// Gets whether the evaluation stack has to be empty at a merge point, so that the values of the operand stack get there in CIL variables.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public bool PassesStackInVariables(MergePoint mergePoint) => mergePoint.Number < _passesStackInVariables.Length && _passesStackInVariables[mergePoint.Number];

}
