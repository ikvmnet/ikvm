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
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
sealed class MethodLayout<TJvmType>
    where TJvmType : notnull
{

    /// <summary>
    /// How often the try blocks may be created again because a handler can't become a fault handler. After that there are no fault handlers.
    /// </summary>
    const int MaxRounds = 100;

    readonly LayoutItem[] _items;

    /// <summary>
    /// The instructions that load a lock which a finally handler releases.
    /// </summary>
    readonly HashSet<int>? _removedReleases;

    /// <summary>
    /// For each merge point whether it gets the operand stack in CIL variables, by its number. The array is empty if none of them does.
    /// </summary>
    readonly bool[] _passesStackInVariables;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="items"></param>
    /// <param name="blocks"></param>
    /// <param name="removedReleases"></param>
    MethodLayout(MethodAnalysis<TJvmType> analysis, LayoutItem[] items, TryBlockTree blocks, HashSet<int>? removedReleases)
    {
        Analysis = analysis;
        Blocks = blocks;
        _items = items;
        _removedReleases = removedReleases;
        _passesStackInVariables = EvaluationStack.FindEmptyMergePoints(analysis.Code, analysis.States, analysis.MergePoints, blocks);
    }

    /// <summary>
    /// Creates the layout of a method. Handlers that only clean up become fault handlers, unless their copies get too large.
    /// </summary>
    /// <param name="analysis">What the analyzer has found out about the method.</param>
    /// <returns></returns>
    /// <exception cref="BytecodeVerificationException">The method would need too many try blocks.</exception>
    public static MethodLayout<TJvmType> Create(MethodAnalysis<TJvmType> analysis)
    {
        var code = analysis.Code;
        if (code.ExceptionTable.Length == 0)
            return new(analysis, [new(LayoutItemKind.Instructions, 0, code.Count)], TryBlockTree.Empty, removedReleases: null);

        var states = analysis.States;
        var branches = TryBlocks.FindBranches(code, states);
        var faultHandlers = FaultHandlers.FindCandidates(code, states, branches);

        // which handlers are suitable depends on the try blocks, and where those end depends on the handlers
        var blocks = TryBlocks.Create(code, states, branches, faultHandlers);
        for (var i = 0; FaultHandlers.RemoveUnsuitable(faultHandlers, code, states, analysis.LoadCounts, branches, blocks); i++)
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

        return new(analysis, items, blocks, removedReleases);
    }

    /// <summary>
    /// Gets what the analyzer has found out about the method.
    /// </summary>
    public MethodAnalysis<TJvmType> Analysis { get; }

    /// <summary>
    /// Gets what has to be written, one after the other.
    /// </summary>
    public ReadOnlySpan<LayoutItem> Items => _items;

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
    /// <param name="mergePoint">The number of the merge point.</param>
    /// <returns></returns>
    public bool PassesStackInVariables(int mergePoint) => _passesStackInVariables.Length != 0 && _passesStackInVariables[mergePoint];

}
