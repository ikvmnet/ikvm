using System;

using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

partial class MethodAnalyzer<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// How many instructions a method may have so that what is only needed for a moment is on the stack.
    /// </summary>
    const int MaxStackCount = 1024;

    /// <summary>
    /// The indexes of the instructions that load or store the field $assertionsDisabled, if the class is compiled without assertions.
    /// </summary>
    readonly ArrayBuilder<int> _assertionStatusAccesses = new();

    /// <summary>
    /// Removes the assertions. This has to be done after the walk, because assertions have to be correct even if they are never executed.
    /// </summary>
    void RemoveAssertions()
    {
        _code = Assertions.Remove(_code, _states.AsSpan(), _assertionStatusAccesses.AsSpan());

        Span<bool> isReachable = _code.Count < MaxStackCount ? stackalloc bool[MaxStackCount] : new bool[_code.Count + 1];
        isReachable = isReachable.Slice(0, _code.Count + 1);
        Reachability.Find(_code, start: 0, isReachable);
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
        if (CountsAsLoad(_analysis.GetOutgoingStack(index).Top.Type))
            _variables.RemoveLoad(_states[index].Variable);
    }

}
