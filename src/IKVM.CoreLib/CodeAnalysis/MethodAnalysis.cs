using System;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The notes that the analyzer leaves about a method whose code is correct: for each instruction whether it can be executed, the operand stack
/// before and after it and the CIL variable that it works with, for each merge point what is known there, and for each CIL variable what it
/// holds.
/// </summary>
/// <remarks>
/// They never change. Everything is in a few arrays, and the notes refer to each other by numbers.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
sealed class MethodAnalysis<TJvmType>
    where TJvmType : notnull
{

    readonly InstructionState[] _states;
    readonly OperandStackEntry<TJvmType>[] _stackEntries;
    readonly OperandConversion<TJvmType>[] _conversions;
    readonly MergePoint[] _mergePoints;
    readonly StoredValue<TJvmType>[] _mergePointValues;
    readonly CilVariableInfo<TJvmType>[] _variables;
    readonly int[] _loadCounts;
    readonly InitializedVariable[] _initializedVariables;
    readonly LocalVariableScope[] _scopes;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states">What is known about each instruction, and about the end of the code.</param>
    /// <param name="stackEntries">The values that are on the operand stack anywhere in the method. The first one stands for the empty stack.</param>
    /// <param name="conversions">The operands that have to be converted, one instruction after the other.</param>
    /// <param name="mergePoints">The merge points by their number. The first one stands for none.</param>
    /// <param name="mergePointValues">The local variables and the operand stacks at all merge points.</param>
    /// <param name="variables">The CIL variables by their number. The first one stands for none.</param>
    /// <param name="loadCounts">How many instructions load each CIL variable, by its number.</param>
    /// <param name="initializedVariables"></param>
    /// <param name="scopes"></param>
    public MethodAnalysis(JvmCode code, InstructionState[] states, OperandStackEntry<TJvmType>[] stackEntries, OperandConversion<TJvmType>[] conversions, MergePoint[] mergePoints, StoredValue<TJvmType>[] mergePointValues, CilVariableInfo<TJvmType>[] variables, int[] loadCounts, InitializedVariable[] initializedVariables, LocalVariableScope[] scopes)
    {
        Code = code;
        _states = states;
        _stackEntries = stackEntries;
        _conversions = conversions;
        _mergePoints = mergePoints;
        _mergePointValues = mergePointValues;
        _variables = variables;
        _loadCounts = loadCounts;
        _initializedVariables = initializedVariables;
        _scopes = scopes;
    }

    /// <summary>
    /// Gets the instructions. There is no jsr and no ret among those that can be executed: each is a goto now, because every call of a
    /// subroutine has a copy of its own. And if the class is compiled without assertions, a goto skips each of them.
    /// </summary>
    public JvmCode Code { get; }

    #region Instructions

    /// <summary>
    /// Gets what is known about an instruction.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public ref readonly InstructionState this[int index] => ref _states[index];

    /// <summary>
    /// Gets what is known about each instruction, and about the end of the code.
    /// </summary>
    public ReadOnlySpan<InstructionState> States => _states;

    /// <summary>
    /// Gets the operand stack before an instruction is executed.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public OperandStack<TJvmType> GetIncomingStack(int index) => new(_stackEntries, _states[index].IncomingStack);

    /// <summary>
    /// Gets the operand stack that an instruction leaves to all instructions which can follow it.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public OperandStack<TJvmType> GetOutgoingStack(int index) => new(_stackEntries, _states[index].OutgoingStack);

    /// <summary>
    /// Gets the operands of an instruction that have to be converted before it is executed.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public ReadOnlySpan<OperandConversion<TJvmType>> GetConversions(int index) => new(_conversions, _states[index].FirstConversionIndex, _states[index].ConversionCount);

    /// <summary>
    /// Gets the instruction that has pushed a value, or <c>null</c> if there can be several.
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    public JvmInstruction? GetProducer(in OperandStackEntry<TJvmType> entry) => entry.Producer == OperandStackEntry<TJvmType>.UnknownProducer ? null : Code[entry.Producer];

    /// <summary>
    /// Gets whether an instruction can't be executed several times while the method runs, because nothing branches to an instruction before it.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool IsExecutedOnce(int index) => MergePoints.IsEmpty || index < MergePoints[0].InstructionIndex;

    #endregion

    #region Merge points

    /// <summary>
    /// Gets the merge points in the order of the code.
    /// </summary>
    public ReadOnlySpan<MergePoint> MergePoints => _mergePoints.AsSpan(1);

    /// <summary>
    /// Gets the merge point at an instruction. If there is none, it is one without values.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public ref readonly MergePoint GetMergePoint(int index) => ref _mergePoints[_states[index].MergePoint];

    /// <summary>
    /// Gets the local variables at a merge point.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public ReadOnlySpan<StoredValue<TJvmType>> GetLocals(in MergePoint mergePoint) => new(_mergePointValues, mergePoint.FirstValueIndex, mergePoint.LocalCount);

    /// <summary>
    /// Gets the values on the operand stack at a merge point, beginning with the bottom of the stack.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <returns></returns>
    public ReadOnlySpan<StoredValue<TJvmType>> GetStack(in MergePoint mergePoint) => new(_mergePointValues, mergePoint.FirstValueIndex + mergePoint.LocalCount, mergePoint.StackCount);

    #endregion

    #region Variables

    /// <summary>
    /// Gets what is known about a CIL variable.
    /// </summary>
    /// <param name="variable"></param>
    /// <returns></returns>
    public ref readonly CilVariableInfo<TJvmType> GetVariable(CilVariable variable) => ref _variables[variable.Number];

    /// <summary>
    /// Gets how many instructions load a CIL variable. If there are none, it doesn't matter what is stored in it. A debugger that shows the variable
    /// counts as another one.
    /// </summary>
    /// <param name="variable"></param>
    /// <returns></returns>
    public int GetLoadCount(CilVariable variable) => _loadCounts[variable.Number];

    /// <summary>
    /// Gets for each CIL variable what <see cref="GetLoadCount"/> says about it, by its number.
    /// </summary>
    public ReadOnlySpan<int> LoadCounts => _loadCounts;

    /// <summary>
    /// Gets the CIL variables in which a new object has to be stored after its constructor has been called, because the Java code had stored the
    /// reference to it before. No Java compiler writes such code.
    /// </summary>
    public ReadOnlySpan<InitializedVariable> InitializedVariables => _initializedVariables;

    /// <summary>
    /// Gets the scopes of the variables of the source, in the order in which they begin. An outer one comes before those in it. There are none
    /// if no debugger shows them. A scope without a CIL variable is one that nothing is ever stored in.
    /// </summary>
    public ReadOnlySpan<LocalVariableScope> Scopes => _scopes;

    #endregion

}
