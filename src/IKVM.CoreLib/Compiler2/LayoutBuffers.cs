using System;
using System.Collections.Generic;

using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The working memory that <see cref="MethodLayout{TJvmType}"/> is created with. It is used again for the next method, so that a method with exception
/// handlers doesn't need a dozen lists of its own.
/// </summary>
/// <remarks>
/// Nothing in it is a part of the result. Whoever uses a list clears it first.
/// </remarks>
sealed class LayoutBuffers : IDisposable
{

    /// <summary>
    /// Gets a list for the branches of the method.
    /// </summary>
    public ArrayBuilder<Branch> Branches { get; } = new();

    /// <summary>
    /// Gets a table for the fault handlers by their first instruction.
    /// </summary>
    public Dictionary<int, FaultHandler> FaultHandlers { get; } = [];

    /// <summary>
    /// Gets a set for the handlers that have already been examined, by their first instruction.
    /// </summary>
    public HashSet<int> ExaminedHandlers { get; } = [];

    /// <summary>
    /// Gets a list for the ranges that the exception table protects.
    /// </summary>
    public ArrayBuilder<ProtectedRange> Ranges { get; } = new();

    /// <summary>
    /// Gets a list for the ranges that cover the same instruction.
    /// </summary>
    public ArrayBuilder<ProtectedRange> ActiveRanges { get; } = new();

    /// <summary>
    /// Gets a list for the ranges that cover the same instruction, without those whose handler is never executed because an inner range has the same one.
    /// </summary>
    public ArrayBuilder<ProtectedRange> VisibleRanges { get; } = new();

    /// <summary>
    /// Gets a set for the handlers of the ranges that cover the same instruction, to find the ranges that have the same one.
    /// </summary>
    public HashSet<(int Handler, int CatchType)> VisibleHandlers { get; } = [];

    /// <summary>
    /// Gets a list for the try blocks.
    /// </summary>
    public ArrayBuilder<TryBlock> Blocks { get; } = new();

    /// <summary>
    /// Gets a list for the numbers of the try blocks around an instruction.
    /// </summary>
    public ArrayBuilder<int> OpenBlocks { get; } = new();

    /// <summary>
    /// Gets a list for the parts of the method in the order in which they are written.
    /// </summary>
    public ArrayBuilder<LayoutItem> Items { get; } = new();

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        Branches.Dispose();
        Ranges.Dispose();
        ActiveRanges.Dispose();
        VisibleRanges.Dispose();
        Blocks.Dispose();
        OpenBlocks.Dispose();
        Items.Dispose();
    }

}
