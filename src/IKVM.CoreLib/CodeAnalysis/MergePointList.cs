using System;

using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The merge points of the method that is being analyzed, with what is known there about the local variables and the operand stack.
/// </summary>
/// <remarks>
/// One object is used for one method after the other.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
sealed class MergePointList<TJvmType> : IDisposable
    where TJvmType : notnull
{

    /// <summary>
    /// The highest number of values that all merge points of a method can have together, so that a class file can't use up all memory. If each of them
    /// gets a CIL variable of its own, one value takes about 140 bytes. No Java compiler writes a method with a tenth of this number.
    /// </summary>
    const int MaxValueCount = 1 << 23;

    /// <summary>
    /// The merge points by their number. The first one stands for none.
    /// </summary>
    readonly ArrayBuilder<MergePoint> _mergePoints = new();

    /// <summary>
    /// The local variables at all merge points.
    /// </summary>
    readonly ArrayBuilder<StoredValue<TJvmType>> _locals = new();

    /// <summary>
    /// The values on the operand stacks at all merge points.
    /// </summary>
    readonly ArrayBuilder<StoredValue<TJvmType>> _stackValues = new();

    /// <summary>
    /// Removes all merge points, to begin with another method.
    /// </summary>
    public void Clear()
    {
        _locals.Clear();
        _stackValues.Clear();
        _mergePoints.Clear();
        _mergePoints.Add(default);        // for MergePoint.None
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _locals.Dispose();
        _stackValues.Dispose();
        _mergePoints.Dispose();
    }

    /// <summary>
    /// Gets the number after that of the last merge point.
    /// </summary>
    public int End => _mergePoints.Count;

    /// <summary>
    /// Gets a merge point by its number. The reference is valid until another one is added.
    /// </summary>
    /// <param name="number"></param>
    /// <returns></returns>
    public ref MergePoint this[int number] => ref _mergePoints[number];

    /// <summary>
    /// Adds a merge point. They have to be added in the order of the code.
    /// </summary>
    /// <param name="index">The index of the instruction.</param>
    /// <param name="isDeclared">Whether the class file declares the types there.</param>
    /// <returns>The merge point. The reference is valid until the next one is added.</returns>
    public ref MergePoint Add(int index, bool isDeclared)
    {
        var number = _mergePoints.Count;
        _mergePoints.Add(new() { Number = number, InstructionIndex = index, IsDeclared = isDeclared });
        return ref _mergePoints[number];
    }

    /// <summary>
    /// Reserves memory for the values at a merge point. None of them can be used at first.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="localCount"></param>
    /// <param name="stackCount"></param>
    /// <returns>Whether there was enough memory.</returns>
    public bool TryAddValues(ref MergePoint mergePoint, int localCount, int stackCount)
    {
        if (_locals.Count + _stackValues.Count + localCount + stackCount > MaxValueCount)
            return false;

        mergePoint.FirstLocalIndex = _locals.Count;
        mergePoint.LocalCount = localCount;
        mergePoint.FirstStackValueIndex = _stackValues.Count;
        mergePoint.StackCount = stackCount;
        mergePoint.HasTypes = true;
        _locals.AddDefault(localCount);
        _stackValues.AddDefault(stackCount);
        return true;
    }

    /// <summary>
    /// Gets the local variables at a merge point.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public Span<StoredValue<TJvmType>> GetLocals(in MergePoint mergePoint) => _locals.AsSpan(mergePoint.FirstLocalIndex, mergePoint.LocalCount);

    /// <summary>
    /// Gets the values on the operand stack at a merge point, beginning with the bottom of the stack.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public Span<StoredValue<TJvmType>> GetStackValues(in MergePoint mergePoint) => _stackValues.AsSpan(mergePoint.FirstStackValueIndex, mergePoint.StackCount);

    /// <summary>
    /// Forgets which merge points the analyzer has already come to, because it begins with a new walk over the code.
    /// </summary>
    public void ClearVisited()
    {
        foreach (ref var mergePoint in _mergePoints.AsSpan())
            mergePoint.IsVisited = false;
    }

    /// <summary>
    /// Forgets the CIL variables at all merge points. The types stay.
    /// </summary>
    public void ClearVariables()
    {
        foreach (ref var value in _locals.AsSpan())
            value.Variable = CilVariable.None;

        foreach (ref var value in _stackValues.AsSpan())
            value.Variable = CilVariable.None;
    }

    /// <summary>
    /// Gets a copy of the merge points, by their number. The first one stands for none.
    /// </summary>
    /// <returns></returns>
    public MergePoint[] ToArray() => _mergePoints.ToArray();

    /// <summary>
    /// Gets a copy of the values on the operand stacks at all merge points.
    /// </summary>
    /// <returns></returns>
    public StoredValue<TJvmType>[] CopyStackValues() => _stackValues.ToArray();

}
