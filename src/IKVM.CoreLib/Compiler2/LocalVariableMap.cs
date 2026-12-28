using System;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Which <see cref="CilVariables{TJvmVerifierSystem, TJvmType}">CIL variables</see> the instructions of a method work with.
/// <see cref="LocalVariableSplitter{TJvmVerifierSystem, TJvmType}"/> fills it.
/// </summary>
sealed class LocalVariableMap : IDisposable
{

    /// <summary>
    /// A CIL variable in which a new object has to be stored after its constructor has been called.
    /// </summary>
    /// <param name="ConstructorCall">The index of the instruction that calls the constructor.</param>
    /// <param name="Variable"></param>
    public readonly record struct InitializedVariable(int ConstructorCall, CilVariable Variable);

    readonly ArrayBuilder<CilVariable> _accessed = new();
    readonly ArrayBuilder<CilVariable> _atMergePoints = new();
    readonly ArrayBuilder<InitializedVariable> _initialized = new();

    /// <summary>
    /// Prepares for another method. The results for the previous one are discarded.
    /// </summary>
    /// <param name="instructionCount"></param>
    /// <param name="mergePointTypeCount">See <see cref="MethodAnalysis{TJvmType}.MergePointTypeCount"/>.</param>
    public void Begin(int instructionCount, int mergePointTypeCount)
    {
        _accessed.Clear();
        _accessed.AddDefault(instructionCount);
        _atMergePoints.Clear();
        _atMergePoints.AddDefault(mergePointTypeCount);
        _initialized.Clear();
    }

    /// <summary>
    /// Gets the CIL variable for the local variable that an instruction loads, stores or increments.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public CilVariable GetAccessedVariable(int index) => _accessed[index];

    /// <summary>
    /// Sets the CIL variable for the local variable that an instruction loads, stores or increments.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="variable"></param>
    public void SetAccessedVariable(int index, CilVariable variable) => _accessed[index] = variable;

    /// <summary>
    /// Gets the CIL variables for the local variables at a merge point.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public Span<CilVariable> GetLocals(MergePoint mergePoint) => _atMergePoints.AsSpan(mergePoint.FirstTypeIndex, mergePoint.LocalCount);

    /// <summary>
    /// Gets the CIL variables that hold the values of the operand stack at a merge point if they can't stay on the evaluation stack. The bottom
    /// of the stack comes first.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public Span<CilVariable> GetStackValues(MergePoint mergePoint) => _atMergePoints.AsSpan(mergePoint.FirstTypeIndex + mergePoint.LocalCount, mergePoint.StackCount);

    /// <summary>
    /// Gets the CIL variables in which a new object has to be stored after its constructor has been called, because the Java code had stored the
    /// reference to it before. No Java compiler writes such code.
    /// </summary>
    public ArrayBuilder<InitializedVariable> InitializedVariables => _initialized;

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _accessed.Dispose();
        _atMergePoints.Dispose();
        _initialized.Dispose();
    }

}
