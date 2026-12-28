using System.Collections.Generic;

using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The variables of the source, for a debugger. Each gets a CIL variable of its own, for as long as it exists.
/// </summary>
/// <remarks>
/// Without a debugger the class file is read without the names, and there are no scopes.
/// </remarks>
/// <typeparam name="TJvmVerifierSystem">What answers the questions about classes.</typeparam>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
sealed class LocalVariableScopes<TJvmVerifierSystem, TJvmType>
    where TJvmVerifierSystem : struct, Verification.IJvmVerifierSystem<TJvmType>
    where TJvmType : notnull
{

    readonly MethodAnalysis _analysis;
    readonly JvmCode _code;
    readonly CilVariables<TJvmVerifierSystem, TJvmType> _variables;

    /// <summary>
    /// The scopes in the order in which they begin. Of those that begin at the same place the longest one comes first, because the others are
    /// nested in it.
    /// </summary>
    readonly List<LocalVariableScope> _scopes = [];

    /// <summary>
    /// What <see cref="GetScopesAt"/> has returned last.
    /// </summary>
    readonly List<LocalVariableScope> _scopesAtOffset = [];

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="analysis"></param>
    /// <param name="variables">The CIL variables of the method. Those that a debugger shows get a name.</param>
    /// <param name="table">The LocalVariableTable attribute of the method.</param>
    /// <param name="isStatic">Whether the method is static.</param>
    public LocalVariableScopes(MethodAnalysis analysis, CilVariables<TJvmVerifierSystem, TJvmType> variables, LocalVariableTable table, bool isStatic)
    {
        _analysis = analysis;
        _code = analysis.Code;
        _variables = variables;

        // "this" has a name without a local variable
        foreach (var entry in table)
            if (entry.Slot > 0 || isStatic)
                _scopes.Add(new(new(entry.StartPc), new(entry.StartPc + entry.Length), entry.Slot, entry.Name.Slot));

        _scopes.Sort(static (first, second) => (first.StartOffset.Value, -first.EndOffset.Value).CompareTo((second.StartOffset.Value, -second.EndOffset.Value)));
        FindVariables();
        RemoveUnnecessaryScopes();
    }

    /// <summary>
    /// Gets the scopes that an instruction is in, the outer ones first.
    /// </summary>
    /// <param name="offset">The bytecode offset of the instruction.</param>
    /// <returns>The scopes. The list is only valid until the next call.</returns>
    public IReadOnlyList<LocalVariableScope> GetScopesAt(BytecodeOffset offset)
    {
        _scopesAtOffset.Clear();
        for (var i = 0; i < _scopes.Count && _scopes[i].StartOffset <= offset; i++)
            if (_scopes[i].Contains(offset))
                _scopesAtOffset.Add(_scopes[i]);

        return _scopesAtOffset;
    }

    #region Finding the variables

    /// <summary>
    /// Finds out which CIL variable belongs to each scope.
    /// </summary>
    void FindVariables()
    {
        for (var i = 0; i < _variables.ParameterCount; i++)
        {
            var parameter = CilVariable.FromParameter(i);
            AddVariable(FindScope(_variables.GetOrigin(parameter).Index, default, default), parameter);
        }

        for (var i = 0; i < _code.Count; i++)
        {
            ref readonly var instruction = ref _code[i];
            if (!instruction.AccessesLocal || !_analysis[i].IsReachable)
                continue;

            // the scope of a variable begins after the store that gives it its first value
            var nextOffset = instruction.StoresLocal ? _code[i + 1].Offset : instruction.Offset;
            AddVariable(FindScope(instruction.LocalIndex, instruction.Offset, nextOffset), _analysis[i].Variable);
        }

        for (var i = 0; i < _scopes.Count; i++)
            if (_scopes[i].Variable != CilVariable.None)
                _variables.SetNamed(_scopes[i].Variable, i);
    }

    /// <summary>
    /// Finds the scope that an instruction works with.
    /// </summary>
    /// <param name="localIndex"></param>
    /// <param name="offset">The bytecode offset of the instruction.</param>
    /// <param name="nextOffset">The highest offset at which the scope can begin, if it hasn't begun yet.</param>
    /// <returns>The index of the scope, or <c>null</c> if the class file doesn't say anything about the local variable.</returns>
    int? FindScope(int localIndex, BytecodeOffset offset, BytecodeOffset nextOffset)
    {
        int? next = null;
        for (var i = 0; i < _scopes.Count && _scopes[i].StartOffset <= nextOffset; i++)
        {
            if (_scopes[i].LocalIndex != localIndex)
                continue;

            if (_scopes[i].Contains(offset))
                return i;

            if (_scopes[i].StartOffset > offset)
                next ??= i;
        }

        return next;
    }

    /// <summary>
    /// Adds a CIL variable to a scope. All that belong to the same scope become one, because a debugger only looks in one place.
    /// </summary>
    /// <param name="index">The index of the scope, or <c>null</c> if there is none.</param>
    /// <param name="variable"></param>
    void AddVariable(int? index, CilVariable variable)
    {
        if (index is not { } i || !_variables.HasValue(variable))
            return;

        if (_scopes[i].Variable == CilVariable.None)
            _scopes[i] = _scopes[i] with { Variable = variable };
        else
            _variables.UniteNamed(_scopes[i].Variable, variable);
    }

    /// <summary>
    /// Removes the scopes that say nothing about a local variable of the method: nothing is stored in it, or it is a parameter, whose name is in
    /// the signature.
    /// </summary>
    void RemoveUnnecessaryScopes()
    {
        for (var i = _scopes.Count - 1; i >= 0; i--)
            if (_scopes[i].Variable == CilVariable.None || _variables.IsArgument(_scopes[i].Variable, out _))
                _scopes.RemoveAt(i);
    }

    #endregion

}
