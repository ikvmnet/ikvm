using System;

namespace IKVM.CoreLib.CodeAnalysis;

/// <remarks>
/// The local variables: what they hold, and the CIL variable that each store gets.
/// </remarks>
partial class MethodAnalyzer<TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod>
{

    /// <summary>
    /// Whether the walk assigns CIL variables. It doesn't while only the types at the merge points are looked for, and not in code that can't be
    /// executed.
    /// </summary>
    bool _assignsVariables;

    /// <summary>
    /// Goes to the beginning of the method, where the local variables hold the arguments.
    /// </summary>
    void SetToMethodEntry()
    {
        _index = 0;
        _stackTop = 0;
        _hasTypes = true;
        _isReachable = true;
        _assignsVariables = true;
        _isThisUninitialized = HasUninitializedThis;
        _haveLocalsChanged = false;
        Array.Clear(_locals, 0, _maxLocals);

        var localIndex = 0;
        if (!_context.IsStatic(_method))
        {
            // until another constructor has been called, "this" can only be loaded from the argument
            var variable = _variables.AddParameter(_types.CurrentClass, localIndex);
            AddArgument(_isThisUninitialized ? new(_types.UninitializedThis, CilVariable.None) : new(_types.CurrentClass, variable), ref localIndex);
        }

        for (var i = 0; i < _context.GetParameterCount(_method); i++)
        {
            var type = _types.GetVerificationType(_context.GetParameterType(_method, i));
            AddArgument(new(_types.ToComputationalType(type), _variables.AddParameter(type, localIndex)), ref localIndex);
        }
    }

    /// <summary>
    /// Puts an argument into the next local variables.
    /// </summary>
    /// <param name="argument"></param>
    /// <param name="localIndex">The first one that is free.</param>
    void AddArgument(StoredValue<TJvmType> argument, ref int localIndex)
    {
        if (localIndex + argument.Type.Size > _maxLocals)
            throw CreateException("Arguments can't fit into locals");

        _locals[localIndex] = argument;
        localIndex += argument.Type.Size;
    }

    /// <summary>
    /// Verifies an instruction that pushes the value of a local variable.
    /// </summary>
    /// <param name="localIndex"></param>
    /// <param name="kind"></param>
    void Load(int localIndex, OperandKind kind)
    {
        ref readonly var local = ref GetLocal(localIndex, kind);
        _states[_index].Variable = local.Variable;

        if (_assignsVariables && CountsAsLoad(local.Type))
            _variables.AddLoad(local.Variable);

        Push(local.Type);
    }

    /// <summary>
    /// Gets whether the CIL loads a variable for a value. It pushes null as a constant.
    /// </summary>
    /// <param name="type">The type of the value.</param>
    /// <returns></returns>
    static bool CountsAsLoad(in VerificationType<TJvmType> type) => type.IsStoredInVariable && type.Kind != JvmTypeKind.Null;

    /// <summary>
    /// Stores a value in a local variable, which becomes a new CIL variable by that. If instructions can load what this one and another one have
    /// stored, a merge point makes one variable of the two.
    /// </summary>
    /// <param name="localIndex"></param>
    /// <param name="type"></param>
    /// <param name="isNewObject">Whether the value is an object that has just been created.</param>
    void Store(int localIndex, in VerificationType<TJvmType> type, bool isNewObject = false)
    {
        var variable = CilVariable.None;
        if (_assignsVariables)
            variable = _variables.AddWithValue(new(VariableOriginKind.LocalVariable, localIndex), type, previous: _locals[localIndex].Variable, isNewObject);

        SetLocal(localIndex, new(type, variable));
        _states[_index].Variable = variable;
    }

    /// <summary>
    /// Verifies iinc.
    /// </summary>
    /// <param name="localIndex"></param>
    void Increment(int localIndex)
    {
        var variable = GetLocal(localIndex, OperandKind.Int).Variable;
        _states[_index].Variable = variable;
        if (_assignsVariables)
            _variables.AddValue(variable, _types.Int, _types.Int);

        // it may have been a boolean before
        if (_locals[localIndex].Type.Kind != JvmTypeKind.Int)
            SetLocal(localIndex, new(_types.Int, variable));
    }

    /// <summary>
    /// Gets what a local variable holds, and throws if it isn't what the instruction needs.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="kind"></param>
    /// <returns></returns>
    ref readonly StoredValue<TJvmType> GetLocal(int index, OperandKind kind)
    {
        ref readonly var local = ref _locals[index];

        // aload also loads an object whose constructor hasn't been called yet
        if (kind == OperandKind.Object ? !local.Type.IsReference : !IsOperandOfKind(local.Type, kind))
            throw CreateException($"Bad local variable type: expected {GetDisplayName(kind)} in local variable {index}, found {GetDisplayName(local.Type)}");

        return ref local;
    }

    /// <summary>
    /// Sets what a local variable holds. What another value used of the same variables is lost.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="value"></param>
    void SetLocal(int index, in StoredValue<TJvmType> value)
    {
        // the second half of a long or a double is overwritten, so its first half can't be used any more
        if (index > 0 && _locals[index - 1].Type.IsCategory2)
            _locals[index - 1] = default;

        if (value.Type.IsCategory2)
            _locals[index + 1] = default;

        _locals[index] = value;
        _haveLocalsChanged = true;
        _hasStoredUninitialized |= value.Type.IsUninitialized;
    }

}
