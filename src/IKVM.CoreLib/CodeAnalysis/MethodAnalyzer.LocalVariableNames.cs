using System.Collections.Generic;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <remarks>
/// The names that a debugger shows. Each variable of the source gets a CIL variable of its own for as long as it exists.
/// </remarks>
partial class MethodAnalyzer<TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod>
{

    /// <summary>
    /// The scopes of the variables of the source, in the order in which they begin. Of those that begin at the same place the longest one comes first,
    /// because the others are nested in it.
    /// </summary>
    readonly List<LocalVariableScope> _scopes = [];

    /// <summary>
    /// Finds out which CIL variable belongs to each scope, and gives it its name.
    /// </summary>
    void NameVariables()
    {
        ReadScopes();
        for (var i = 0; i < _variables.ParameterCount; i++)
        {
            var parameter = CilVariable.FromParameter(i);
            AddToScope(FindScope(_variables.GetOrigin(parameter).Index, default, default), parameter);
        }

        for (var i = 0; i < _code.Count; i++)
        {
            ref readonly var instruction = ref _code[i];
            if (!instruction.AccessesLocal || !_states[i].IsReachable)
                continue;

            // the scope of a variable begins after the store that gives it its first value
            var nextOffset = instruction.StoresLocal ? _code[i + 1].Offset : instruction.Offset;
            AddToScope(FindScope(instruction.LocalIndex, instruction.Offset, nextOffset), _states[i].Variable);
        }

        for (var i = 0; i < _scopes.Count; i++)
            if (_scopes[i].Variable != CilVariable.None)
                _variables.SetNamed(_scopes[i].Variable, i);
    }

    /// <summary>
    /// Reads the LocalVariableTable attribute of the method. "This" has a name without it.
    /// </summary>
    /// <exception cref="MalformedAttributeException">An entry names something else than a string as the name of its variable.</exception>
    void ReadScopes()
    {
        foreach (var entry in _context.GetLocalVariableTable(_method))
        {
            if (_context.GetConstantKind(entry.Name.Slot) != ConstantKind.Utf8)
                throw new MalformedAttributeException(new(entry.StartPc), $"Name index {entry.Name.Slot} in LocalVariableTable has bad constant type");

            if (entry.Slot > 0 || _context.IsStatic(_method))
                _scopes.Add(new(new(entry.StartPc), new(entry.StartPc + entry.Length), entry.Slot, entry.Name.Slot));
        }

        _scopes.Sort(static (first, second) => (first.StartOffset.Value, -first.EndOffset.Value).CompareTo((second.StartOffset.Value, -second.EndOffset.Value)));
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
    void AddToScope(int? index, CilVariable variable)
    {
        if (index is not { } i || !_variables.HasValue(variable))
            return;

        if (_scopes[i].Variable == CilVariable.None)
            _scopes[i] = _scopes[i] with { Variable = variable };
        else
            _variables.UniteNamed(_scopes[i].Variable, variable);
    }

}
