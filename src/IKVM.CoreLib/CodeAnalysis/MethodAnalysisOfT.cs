using System;

using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What the verifier has found out about a method whose code is correct: which instructions can be executed, where several control flow paths
/// meet, and the types of all values.
/// </summary>
/// <remarks>
/// One object is used for one method after the other.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
sealed class MethodAnalysis<TJvmType> : MethodAnalysis
    where TJvmType : notnull
{

    /// <summary>
    /// The highest number of types that all merge points of a method can have together, so that a class file can't use up all memory. A method would
    /// need many thousands of local variables and of branches to have more.
    /// </summary>
    const int MaxMergePointTypeCount = 1 << 26;

    readonly ArrayBuilder<OperandStack<TJvmType>.Node> _stackNodes = new();
    readonly ArrayBuilder<OperandConversion<TJvmType>> _conversions = new();
    readonly ArrayBuilder<VerificationType<TJvmType>> _mergePointTypes = new();
    readonly ArrayBuilder<VerificationType<TJvmType>> _caughtTypes = new();
    readonly ArrayBuilder<InitializedLocal<TJvmType>> _initializedLocals = new();

    /// <inheritdoc />
    public override void Begin(JvmMethod method, JvmCode code)
    {
        base.Begin(method, code);
        _mergePointTypes.Clear();
        _caughtTypes.Clear();
        _caughtTypes.AddDefault(code.ExceptionTable.Length);
        BeginPass();
    }

    /// <summary>
    /// Prepares for a pass over all instructions, which finds everything anew but the types at the merge points.
    /// </summary>
    public void BeginPass()
    {
        _conversions.Clear();
        _initializedLocals.Clear();
        EmptyStack = OperandStack<TJvmType>.CreateEmpty(_stackNodes);
    }

    #region Operand stacks

    /// <summary>
    /// Gets an empty operand stack. All others are made from it.
    /// </summary>
    public OperandStack<TJvmType> EmptyStack { get; private set; }

    /// <summary>
    /// Gets the operand stack before an instruction is executed.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public OperandStack<TJvmType> GetIncomingStack(int index) => new(_stackNodes, this[index].IncomingStackNode);

    /// <summary>
    /// Gets the operand stack that an instruction leaves to all instructions which can follow it.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public OperandStack<TJvmType> GetOutgoingStack(int index) => new(_stackNodes, this[index].OutgoingStackNode);

    #endregion

    #region Merge points

    /// <summary>
    /// Gets the number of types at all merge points together. See <see cref="MergePoint.FirstTypeIndex"/>.
    /// </summary>
    public int MergePointTypeCount => _mergePointTypes.Count;

    /// <summary>
    /// Gets the types of the local variables at a merge point.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public Span<VerificationType<TJvmType>> GetLocals(MergePoint mergePoint) => _mergePointTypes.AsSpan(mergePoint.FirstTypeIndex, mergePoint.LocalCount);

    /// <summary>
    /// Gets the types of the values on the operand stack at a merge point, beginning with the bottom of the stack.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public Span<VerificationType<TJvmType>> GetStack(MergePoint mergePoint) => _mergePointTypes.AsSpan(mergePoint.FirstTypeIndex + mergePoint.LocalCount, mergePoint.StackCount);

    /// <summary>
    /// Reserves memory for the types of a merge point. They are all <see cref="VerificationType{TJvmType}.Top"/> at first.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="localCount"></param>
    /// <param name="stackCount"></param>
    /// <returns>Whether there was enough memory.</returns>
    public bool TryAddTypes(MergePoint mergePoint, int localCount, int stackCount)
    {
        if (_mergePointTypes.Count + localCount + stackCount > MaxMergePointTypeCount)
            return false;

        mergePoint.SetTypes(_mergePointTypes.Count, localCount, stackCount);
        _mergePointTypes.AddDefault(localCount + stackCount);
        return true;
    }

    #endregion

    #region Conversions, exceptions and objects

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

    /// <summary>
    /// Gets the local variables which hold an object that a constructor call has initialized. The calls are in the order of the code.
    /// </summary>
    public ArrayBuilder<InitializedLocal<TJvmType>> InitializedLocals => _initializedLocals;

    #endregion

    /// <inheritdoc />
    public override void Dispose()
    {
        base.Dispose();
        _stackNodes.Dispose();
        _conversions.Dispose();
        _mergePointTypes.Dispose();
        _caughtTypes.Dispose();
        _initializedLocals.Dispose();
    }

}
