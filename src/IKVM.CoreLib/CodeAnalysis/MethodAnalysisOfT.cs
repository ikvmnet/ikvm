using System;

using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The notes that the verifier leaves about a method whose code is correct: for each instruction whether it can be executed, the operand stack
/// before and after it and the CIL variable that it works with, and for each merge point what is known there.
/// </summary>
/// <remarks>
/// One object is used for one method after the other. Everything is in a few lists, and the notes refer to each other by numbers.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
sealed class MethodAnalysis<TJvmType> : MethodAnalysis
    where TJvmType : notnull
{

    /// <summary>
    /// The highest number of values that all merge points of a method can have together, so that a class file can't use up all memory. A method
    /// would need many thousands of local variables and of branches to have more.
    /// </summary>
    const int MaxMergePointValueCount = 1 << 26;

    readonly ArrayBuilder<StoredValue<TJvmType>> _mergePointValues = new();
    readonly ArrayBuilder<OperandConversion<TJvmType>> _conversions = new();
    readonly ArrayBuilder<VerificationType<TJvmType>> _caughtTypes = new();

    /// <inheritdoc />
    public override void Begin(JvmMethod method, JvmCode code)
    {
        base.Begin(method, code);
        _mergePointValues.Clear();
        _caughtTypes.Clear();
        _caughtTypes.AddDefault(code.ExceptionTable.Length);
        BeginPass();
    }

    /// <summary>
    /// Prepares for a pass over the instructions, which finds everything anew but the types at the merge points.
    /// </summary>
    public void BeginPass()
    {
        StackEntries.Clear();
        StackEntries.Add(default);      // number 0 is the empty stack
        _conversions.Clear();
        InitializedVariables.Clear();
    }

    /// <inheritdoc />
    public override void Dispose()
    {
        base.Dispose();
        StackEntries.Dispose();
        _mergePointValues.Dispose();
        _conversions.Dispose();
        _caughtTypes.Dispose();
        InitializedVariables.Dispose();
    }

    #region Operand stacks

    /// <summary>
    /// Gets the values that are on the operand stack anywhere in the method. The first one stands for the empty stack.
    /// </summary>
    public ArrayBuilder<OperandStackEntry<TJvmType>> StackEntries { get; } = new();

    /// <summary>
    /// Gets the operand stack before an instruction is executed.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public OperandStack<TJvmType> GetIncomingStack(int index) => new(StackEntries, this[index].IncomingStack);

    /// <summary>
    /// Gets the operand stack that an instruction leaves to all instructions which can follow it.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public OperandStack<TJvmType> GetOutgoingStack(int index) => new(StackEntries, this[index].OutgoingStack);

    #endregion

    #region Merge points

    /// <summary>
    /// Gets the local variables at a merge point.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public Span<StoredValue<TJvmType>> GetLocals(MergePoint mergePoint) => _mergePointValues.AsSpan(mergePoint.FirstValueIndex, mergePoint.LocalCount);

    /// <summary>
    /// Gets the values on the operand stack at a merge point, beginning with the bottom of the stack.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public Span<StoredValue<TJvmType>> GetStack(MergePoint mergePoint) => _mergePointValues.AsSpan(mergePoint.FirstValueIndex + mergePoint.LocalCount, mergePoint.StackCount);

    /// <summary>
    /// Reserves memory for the values at a merge point. None of them can be used at first.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="localCount"></param>
    /// <param name="stackCount"></param>
    /// <returns>Whether there was enough memory.</returns>
    public bool TryAddValues(MergePoint mergePoint, int localCount, int stackCount)
    {
        if (_mergePointValues.Count + localCount + stackCount > MaxMergePointValueCount)
            return false;

        mergePoint.SetValues(_mergePointValues.Count, localCount, stackCount);
        _mergePointValues.AddDefault(localCount + stackCount);
        return true;
    }

    /// <summary>
    /// Forgets the CIL variables at all merge points. The types stay.
    /// </summary>
    public void ClearVariables()
    {
        foreach (ref var value in _mergePointValues.AsSpan())
            value.Variable = CilVariable.None;
    }

    /// <summary>
    /// Gets the CIL variables in which a new object has to be stored after its constructor has been called, because the Java code had stored the
    /// reference to it before. No Java compiler writes such code.
    /// </summary>
    public ArrayBuilder<InitializedVariable> InitializedVariables { get; } = new();

    #endregion

    #region Conversions and exceptions

    /// <summary>
    /// Gets the operands of an instruction that have to be converted before it is executed.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public ReadOnlySpan<OperandConversion<TJvmType>> GetConversions(int index) => _conversions.AsSpan(this[index].FirstConversionIndex, this[index].ConversionCount);

    /// <summary>
    /// Adds an operand that has to be converted. Those of an instruction have to be added one after the other.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="conversion"></param>
    public void AddConversion(int index, in OperandConversion<TJvmType> conversion)
    {
        ref var state = ref this[index];
        if (state.ConversionCount == 0)
            state.FirstConversionIndex = _conversions.Count;

        _conversions.Add(conversion);
        state.ConversionCount++;
    }

    /// <summary>
    /// Gets the type of the exceptions that each handler of the exception table catches.
    /// </summary>
    public Span<VerificationType<TJvmType>> CaughtTypes => _caughtTypes.AsSpan();

    #endregion

}
