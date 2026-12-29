using System;

using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <remarks>
/// The notes that change when the assertions are removed.
/// </remarks>
partial class MethodAnalyzer<TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod>
{

    /// <summary>
    /// The number of instructions below which working memory is allocated with stackalloc.
    /// </summary>
    const int StackallocThreshold = 1024;

    /// <summary>
    /// The indexes of the instructions that load or store the field $assertionsDisabled, if the class is compiled without assertions.
    /// </summary>
    readonly ArrayBuilder<int> _assertionStatusAccesses = new();

    /// <summary>
    /// Removes the assertions. This has to be done after the walk, because assertions have to be correct even if they are never executed.
    /// </summary>
    void RemoveAssertions()
    {
        _code = Assertions.Remove(_code, _states, _assertionStatusAccesses.AsSpan());

        Span<bool> isReachable = _code.Count < StackallocThreshold ? stackalloc bool[StackallocThreshold] : new bool[_code.Count + 1];
        isReachable = isReachable.Slice(0, _code.Count + 1);
        var stepCount = 0L;
        Reachability.Find(_code, start: 0, isReachable, ref stepCount);
        for (var i = 0; i < _code.Count; i++)
        {
            if (!_states[i].IsReachable || isReachable[i])
                continue;

            // nothing has to be stored only for an assertion
            _states[i].IsReachable = false;
            if (_code[i].LoadsLocal)
                RemoveLoad(i);
        }
    }

    /// <summary>
    /// Takes back that an instruction loads a local variable.
    /// </summary>
    /// <param name="index"></param>
    void RemoveLoad(int index)
    {
        if (CountsAsLoad(_stackEntries[_states[index].OutgoingStackTop].Type))
            _variables.RemoveLoad(_states[index].Variable);
    }

}
