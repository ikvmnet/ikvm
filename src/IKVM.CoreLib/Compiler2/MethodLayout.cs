using System;

using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The order in which the instructions of a method are written, and where its try blocks begin and end.
/// </summary>
/// <remarks>
/// The order is that of the Java code, with one exception: <c>ILGenerator</c> writes a handler directly after its try block. For a catch handler a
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
    /// For each instruction whether it loads a lock which a finally handler releases. The array is empty if none does.
    /// </summary>
    readonly bool[] _removedReleases;

    /// <summary>
    /// For each merge point whether the evaluation stack has to be empty there, by its number. The array is empty if there is no value on the operand
    /// stack at any merge point.
    /// </summary>
    readonly bool[] _requiresEmptyStack;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="items"></param>
    /// <param name="blocks"></param>
    /// <param name="removedReleases"></param>
    /// <param name="requiresEmptyStack"></param>
    MethodLayout(MethodAnalysis<TJvmType> analysis, LayoutItem[] items, TryBlockTree blocks, bool[] removedReleases, bool[] requiresEmptyStack)
    {
        Analysis = analysis;
        Blocks = blocks;
        _items = items;
        _removedReleases = removedReleases;
        _requiresEmptyStack = requiresEmptyStack;
    }

    /// <summary>
    /// Creates the layout of a method. Handlers that only clean up become fault handlers if they can (see <see cref="FaultHandlers"/>), unless their copies
    /// get too large.
    /// </summary>
    /// <param name="analysis">What the analyzer has found out about the method.</param>
    /// <param name="buffers"></param>
    /// <returns></returns>
    /// <exception cref="BytecodeVerificationException">The method would need too many try blocks.</exception>
    public static MethodLayout<TJvmType> Create(MethodAnalysis<TJvmType> analysis, LayoutBuffers buffers)
    {
        var code = analysis.Code;
        var states = analysis.States;
        var blocks = TryBlockTree.Empty;
        LayoutItem[]? items = [new(LayoutItemKind.Instructions, 0, code.Count)];
        bool[] removedReleases = [];

        if (code.ExceptionTable.Length > 0)
        {
            var branches = TryBlocks.FindBranches(code, states, buffers.Branches);
            var faultHandlers = buffers.FaultHandlers;
            FaultHandlers.FindCandidates(code, states, branches, buffers);

            // which handlers are suitable depends on the try blocks, and where those end depends on the handlers
            var rounds = 0;
            do
            {
                if (rounds++ > MaxRounds)
                    faultHandlers.Clear();

                blocks = TryBlocks.Create(code, states, branches, faultHandlers, buffers);
            }
            while (FaultHandlers.RemoveUnsuitable(faultHandlers, code, states, analysis.LoadCounts, branches, blocks));

            var synchronizedBlocks = SynchronizedBlocks.Find(code, states, blocks, faultHandlers, out removedReleases);
            items = LayoutItems.TryCreate(code, states, blocks, faultHandlers, synchronizedBlocks, buffers.Items);
            if (items == null)
            {
                // without fault handlers every instruction is only written once
                faultHandlers.Clear();
                removedReleases = [];
                blocks = TryBlocks.Create(code, states, branches, faultHandlers, buffers);
                items = LayoutItems.TryCreate(code, states, blocks, faultHandlers, synchronizedBlocks: [], buffers.Items)!;
            }
        }

        var requiresEmptyStack = EvaluationStack.FindEmptyMergePoints(code, states, analysis.MergePoints, blocks);
        return new(analysis, items, blocks, removedReleases, requiresEmptyStack);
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
    public bool IsRemovedRelease(int index) => _removedReleases.Length != 0 && _removedReleases[index];

    /// <summary>
    /// Gets whether the evaluation stack has to be empty at a merge point, so that the values of the operand stack get there in CIL variables.
    /// </summary>
    /// <param name="mergePoint">The number of the merge point.</param>
    /// <returns></returns>
    public bool RequiresEmptyStack(int mergePoint) => _requiresEmptyStack.Length != 0 && _requiresEmptyStack[mergePoint];

}
