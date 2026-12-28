using System;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Splits the local variables of the Java code into CIL variables that are used for one thing only.
/// </summary>
/// <remarks>
/// Every store makes a new CIL variable. Where two of them can be in the same local variable at a merge point, they are the same one. In
/// compiler books the result is called webs.
/// </remarks>
/// <typeparam name="TJvmVerifierSystem">What answers the questions about classes.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
sealed class LocalVariableSplitter<TJvmVerifierSystem, TJvmType> : IDisposable
    where TJvmVerifierSystem : struct, Verification.IJvmVerifierSystem<TJvmType>
    where TJvmType : notnull
{

    readonly VerificationTypeSystem<TJvmVerifierSystem, TJvmType> _types;
    readonly CilVariables<TJvmVerifierSystem, TJvmType> _variables;
    readonly LocalVariableMap _map;

    /// <summary>
    /// The CIL variable that each local variable is at the current instruction.
    /// </summary>
    readonly ArrayBuilder<CilVariable> _locals = new();

    /// <summary>
    /// The method.
    /// </summary>
    MethodAnalysis<TJvmType> _analysis = null!;

    /// <summary>
    /// Whether a local variable has become another CIL variable since they were last merged into the exception handlers.
    /// </summary>
    bool _haveLocalsChanged;

    /// <summary>
    /// The index in <see cref="MethodAnalysis{TJvmType}.InitializedLocals"/> of the first one that belongs to a later instruction.
    /// </summary>
    int _nextInitializedLocal;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="types"></param>
    /// <param name="variables">Gets the CIL variables of each method.</param>
    /// <param name="map">Gets which instruction works with which CIL variable.</param>
    public LocalVariableSplitter(VerificationTypeSystem<TJvmVerifierSystem, TJvmType> types, CilVariables<TJvmVerifierSystem, TJvmType> variables, LocalVariableMap map)
    {
        _types = types;
        _variables = variables;
        _map = map;
    }

    /// <summary>
    /// Finds the CIL variables of a method and which of them each instruction works with, and stores both in the objects that the constructor got.
    /// </summary>
    /// <remarks>
    /// One pass over the instructions is enough, because the verifier has already found out what is known at each merge point.
    /// </remarks>
    /// <param name="analysis"></param>
    /// <param name="parameterTypes">The types of the parameters, without the object of an instance method.</param>
    public void Split(MethodAnalysis<TJvmType> analysis, TJvmType[] parameterTypes)
    {
        _analysis = analysis;
        _haveLocalsChanged = false;
        _nextInitializedLocal = 0;
        _variables.Clear();
        _map.Begin(analysis.Code.Count, analysis.MergePointTypeCount);
        ClearLocals();
        AddParameters(parameterTypes);

        var code = analysis.Code;
        for (var i = 0; i < code.Count; i++)
        {
            ref var state = ref _analysis[i];
            if (state.MergePoint is { } mergePoint)
                PassMergePoint(mergePoint);

            if (!state.IsReachable)
                continue;

            if (_haveLocalsChanged || state.BeginsExceptionRange)
                MergeIntoExceptionHandlers(i);

            UpdateLocals(i);

            foreach (var target in code.GetBranchTargets(i))
                MergeInto(_analysis[target].MergePoint!, _analysis.GetOutgoingStack(i));
        }
    }

    /// <summary>
    /// Lets no local variable have a value.
    /// </summary>
    void ClearLocals()
    {
        _locals.Clear();
        _locals.AddDefault(_analysis.Method.CodeAttribute.MaxLocals);
    }

    /// <summary>
    /// Adds the CIL variables of the parameters.
    /// </summary>
    /// <param name="types"></param>
    void AddParameters(TJvmType[] types)
    {
        var localIndex = 0;
        if (!_analysis.Method.IsStatic)
        {
            // until another constructor has been called, "this" can only be loaded from the argument
            var variable = _variables.AddParameter(_types.CurrentClass, localIndex);
            if (!_analysis[0].IsThisUninitialized)
                _locals[localIndex] = variable;

            localIndex++;
        }

        foreach (var type in types)
        {
            var parameterType = new VerificationType<TJvmType>(type);
            _locals[localIndex] = _variables.AddParameter(parameterType, localIndex);
            localIndex += _types.GetSize(parameterType);
        }
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose() => _locals.Dispose();

    #region Merge points

    /// <summary>
    /// Goes on at a merge point that comes next in the code.
    /// </summary>
    /// <param name="mergePoint"></param>
    void PassMergePoint(MergePoint mergePoint)
    {
        var index = mergePoint.InstructionIndex;
        if (index == 0)
            MergeInto(mergePoint, _analysis.GetIncomingStack(0));
        else if (_analysis[index - 1].IsReachable && _analysis.Code[index - 1].CanFallThrough)
            MergeInto(mergePoint, _analysis.GetOutgoingStack(index - 1));

        if (_analysis[index].IsReachable)
            Enter(mergePoint);
    }

    /// <summary>
    /// Unites the CIL variables that arrive at a merge point with those that are there from elsewhere.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="stack"></param>
    void MergeInto(MergePoint mergePoint, OperandStack<TJvmType> stack)
    {
        MergeLocals(mergePoint);

        var index = mergePoint.StackCount;
        foreach (var entry in stack)
            MergeStackValue(mergePoint, --index, entry.Type);
    }

    /// <summary>
    /// Unites the CIL variables with those of the handlers for the exceptions that an instruction can throw.
    /// </summary>
    /// <param name="index"></param>
    void MergeIntoExceptionHandlers(int index)
    {
        _haveLocalsChanged = false;

        var exceptionTable = _analysis.Code.ExceptionTable;
        for (var i = 0; i < exceptionTable.Length; i++)
        {
            if (!exceptionTable[i].Covers(index))
                continue;

            var mergePoint = _analysis[exceptionTable[i].Handler].MergePoint!;
            MergeLocals(mergePoint);
            MergeStackValue(mergePoint, 0, _analysis.CaughtTypes[i]);
        }
    }

    /// <summary>
    /// Unites the CIL variables for the local variables that can be used at a merge point.
    /// </summary>
    /// <param name="mergePoint"></param>
    void MergeLocals(MergePoint mergePoint)
    {
        var types = _analysis.GetLocals(mergePoint);
        var variables = _map.GetLocals(mergePoint);
        for (var i = 0; i < types.Length; i++)
        {
            if (!_variables.IsStoredInVariable(types[i]))
                continue;

            if (variables[i] == CilVariable.None)
                variables[i] = _locals[i];
            else
                _variables.Unite(variables[i], _locals[i], types[i]);
        }
    }

    /// <summary>
    /// Notes that a value on the operand stack may have to be stored in the CIL variable that a merge point has for it.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="index">The position of the value from the bottom of the stack.</param>
    /// <param name="type"></param>
    void MergeStackValue(MergePoint mergePoint, int index, VerificationType<TJvmType> type)
    {
        ref var variable = ref _map.GetStackValues(mergePoint)[index];
        if (variable == CilVariable.None)
            variable = _variables.Add(new(VariableOriginKind.OperandStack, index));

        if (_variables.IsStoredInVariable(type))
            _variables.AddValue(variable, type, _analysis.GetStack(mergePoint)[index]);
    }

    /// <summary>
    /// Takes over the CIL variables of a merge point. If only instructions further down lead there, it has none yet.
    /// </summary>
    /// <param name="mergePoint"></param>
    void Enter(MergePoint mergePoint)
    {
        ClearLocals();

        var types = _analysis.GetLocals(mergePoint);
        var variables = _map.GetLocals(mergePoint);
        for (var i = 0; i < types.Length; i++)
        {
            if (variables[i] == CilVariable.None && _variables.IsStoredInVariable(types[i]))
                variables[i] = _variables.Add(new(VariableOriginKind.LocalVariable, i));

            _locals[i] = variables[i];
        }

        var stackValues = _map.GetStackValues(mergePoint);
        for (var i = 0; i < stackValues.Length; i++)
            if (stackValues[i] == CilVariable.None)
                stackValues[i] = _variables.Add(new(VariableOriginKind.OperandStack, i));

        _haveLocalsChanged = true;
    }

    #endregion

    #region Instructions

    /// <summary>
    /// Executes an instruction, as far as local variables are concerned.
    /// </summary>
    /// <param name="index"></param>
    void UpdateLocals(int index)
    {
        ref readonly var instruction = ref _analysis.Code[index];
        if (instruction.LoadsLocal)
        {
            Load(index, instruction.LocalIndex, _analysis.GetOutgoingStack(index).Top.Type);
        }
        else if (instruction.StoresLocal)
        {
            Store(index, instruction.LocalIndex, _analysis.GetIncomingStack(index).Top.Type);
        }
        else if (instruction.OpCode == OpCode.Iinc)
        {
            _map.SetAccessedVariable(index, _locals[instruction.LocalIndex]);
            _variables.AddValue(_locals[instruction.LocalIndex], _types.Int, _types.Int);
        }
        else if (instruction.OpCode == OpCode.InvokeSpecial)
        {
            InitializeLocals(index);
        }
    }

    /// <summary>
    /// Loads a local variable.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="localIndex"></param>
    /// <param name="type"></param>
    void Load(int index, int localIndex, VerificationType<TJvmType> type)
    {
        _map.SetAccessedVariable(index, _locals[localIndex]);

        // null is written as a constant
        if (_variables.IsStoredInVariable(type) && _types.GetKind(type) != JvmTypeKind.Null)
            _variables.AddLoad(_locals[localIndex]);
    }

    /// <summary>
    /// Stores a value in a local variable. What was in the same place before can't be used any more, even if only the second half of a long
    /// is overwritten.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="localIndex"></param>
    /// <param name="type"></param>
    void Store(int index, int localIndex, VerificationType<TJvmType> type)
    {
        if (localIndex > 0 && _types.IsCategory2(_variables.GetType(_locals[localIndex - 1])))
            _locals[localIndex - 1] = CilVariable.None;

        if (_types.IsCategory2(type))
            _locals[localIndex + 1] = CilVariable.None;

        var variable = _variables.AddWithValue(new(VariableOriginKind.LocalVariable, localIndex), type, previous: _locals[localIndex]);
        _locals[localIndex] = variable;
        _map.SetAccessedVariable(index, variable);
        _haveLocalsChanged = true;
    }

    /// <summary>
    /// Gives the local variables that already hold a reference to an object new CIL variables if an instruction calls the constructor, because
    /// in .NET the object only exists now.
    /// </summary>
    /// <param name="index"></param>
    void InitializeLocals(int index)
    {
        var initializedLocals = _analysis.InitializedLocals;
        for (; _nextInitializedLocal < initializedLocals.Count; _nextInitializedLocal++)
        {
            var (constructorCall, localIndex, type, isThis) = initializedLocals[_nextInitializedLocal];
            if (constructorCall > index)
                return;

            // the call may belong to code that is never executed
            if (constructorCall < index)
                continue;

            _haveLocalsChanged = true;
            if (isThis && localIndex == 0 && !_analysis.Code.StoresIntoLocal0)
            {
                _locals[0] = CilVariable.FromParameter(0);
                continue;
            }

            _locals[localIndex] = _variables.AddWithValue(new(VariableOriginKind.LocalVariable, localIndex), type);
            _map.InitializedVariables.Add(new(index, _locals[localIndex]));
        }
    }

    #endregion

}
