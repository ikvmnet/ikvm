using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <remarks>
/// The notes while they are being made. <see cref="CreateAnalysis"/> makes the result of them.
/// </remarks>
partial class MethodAnalyzer<TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod>
{

    /// <summary>
    /// The notes about each instruction, and about the end of the code. They become a part of the result, so each method has an array of its own.
    /// </summary>
    InstructionState[] _states = [];

    /// <summary>
    /// The merge points of the method.
    /// </summary>
    readonly MergePointList<TJvmType> _mergePoints = new();

    /// <summary>
    /// All values that have been on the operand stack so far. The first one stands for the empty stack.
    /// </summary>
    readonly ArrayBuilder<OperandStackEntry<TJvmType>> _stackEntries = new();

    /// <summary>
    /// The operands that have to be converted, one instruction after the other.
    /// </summary>
    readonly ArrayBuilder<OperandConversion<TJvmType>> _conversions = new();

    /// <summary>
    /// The CIL variables in which a new object has to be stored after its constructor has been called.
    /// </summary>
    readonly ArrayBuilder<InitializedVariable> _initializedVariables = new();

    /// <summary>
    /// Removes all notes, to begin with another method.
    /// </summary>
    void ClearNotes()
    {
        _states = new InstructionState[_code.Count + 1];
        _mergePoints.Clear();
        ClearWalkNotes();
    }

    /// <summary>
    /// Removes the notes that every walk over the code makes anew. What is known at the merge points stays.
    /// </summary>
    void ClearWalkNotes()
    {
        _conversions.Clear();
        _initializedVariables.Clear();

        // hardly any method pushes more values than it has instructions. The first entry stands for the empty stack
        _stackEntries.Clear();
        _stackEntries.EnsureCapacity(_code.Count + 1);
        _stackEntries.Add(default);
    }

    /// <summary>
    /// Notes that an operand of the current instruction has to be converted.
    /// </summary>
    /// <param name="conversion"></param>
    void AddConversion(in OperandConversion<TJvmType> conversion)
    {
        ref var state = ref _states[_index];
        if (state.ConversionCount == 0)
            state.FirstConversionIndex = _conversions.Count;

        _conversions.Add(conversion);
        state.ConversionCount++;
    }

    /// <summary>
    /// Creates the result. The arrays that it gets are its own.
    /// </summary>
    /// <returns></returns>
    MethodAnalysis<TJvmType> CreateAnalysis()
    {
        var analysis = new MethodAnalysis<TJvmType>(
            _code,
            _states,
            _stackEntries.ToArray(),
            _conversions.ToArray(),
            _mergePoints.ToArray(),
            _mergePoints.CopyStackValues(),
            _variables.ToArray(),
            _variables.GetLoadCounts(),
            _initializedVariables.ToArray(),
            _scopes.ToArray());

        // it belongs to the result from now on
        _states = [];
        return analysis;
    }

}
