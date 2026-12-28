using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

partial class MethodAnalyzer<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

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

        var reachable = new ReachableInstructions(_code, 0);
        for (var i = 0; i < _code.Count; i++)
        {
            if (!_states[i].IsReachable || reachable[i])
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
