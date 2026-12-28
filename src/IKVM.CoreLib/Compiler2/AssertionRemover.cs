
using System;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Removes the assertions from a method whose class is compiled without them.
/// </summary>
/// <remarks>
/// Java compilers read the static field $assertionsDisabled before each assertion. Its value is known here, so the condition becomes a
/// branch, and the assertion can't be reached any more. This can only be done after the verifier, because assertions have to be correct even
/// if they are never executed.
/// </remarks>
sealed class AssertionRemover
{

    /// <summary>
    /// The number of instructions that initialize $assertionsDisabled.
    /// </summary>
    const int InitializerLength = 7;

    readonly MethodAnalysis _analysis;
    readonly JvmCode _code;
    readonly Func<int, bool> _isStatusField;
    readonly Action<int> _removeInstruction;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="analysis">The method. Its instructions are changed, and some of them are not reachable any more.</param>
    /// <param name="isStatusField">Whether a constant with an index names the field $assertionsDisabled of the class.</param>
    /// <param name="removeInstruction">Is called for each instruction that can't be reached any more.</param>
    public AssertionRemover(MethodAnalysis analysis, Func<int, bool> isStatusField, Action<int> removeInstruction)
    {
        _analysis = analysis;
        _code = analysis.Code;
        _isStatusField = isStatusField;
        _removeInstruction = removeInstruction;
    }

    /// <summary>
    /// Removes the assertions.
    /// </summary>
    public void Remove()
    {
        for (var i = 0; i < _code.Count; i++)
            if (IsTest(i))
                Replace(i, JvmInstruction.CreateBranch(OpCode.Goto, _code[i].Offset, _code[i + 1].BranchTarget), _analysis[i].IncomingStack);
            else if (IsInitializer(i))
                RemoveInitializer(i);

        var reachable = new ReachableInstructions(_code, 0);
        for (var i = 0; i < _code.Count; i++)
        {
            if (!_analysis[i].IsReachable || reachable[i])
                continue;

            _analysis[i].IsReachable = false;
            _removeInstruction(i);
        }
    }

    /// <summary>
    /// Gets whether an instruction is the first one of the test that Java compilers put before an assertion:
    /// <c>if (!$assertionsDisabled &amp;&amp; ...)</c>.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsTest(int index) =>
        _code.GetRange(index, _code.Count) is [{ OpCode: OpCode.GetStatic }, { OpCode: OpCode.Ifne }, ..]
        && _isStatusField(_code[index].ConstantIndex)
        && _code.GetIncomingBranchCount(index + 1) == 0;

    /// <summary>
    /// Gets whether an instruction is the first one of the initialization of the field:
    /// <c>static final boolean $assertionsDisabled = !C.class.desiredAssertionStatus();</c>.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsInitializer(int index) =>
        _code.GetRange(index, _code.Count) is
        [
            { OpCode: OpCode.Ldc },
            { OpCode: OpCode.InvokeVirtual },
            { OpCode: OpCode.Ifne },
            { Int32Constant: 1 },
            { OpCode: OpCode.Goto },
            { Int32Constant: 0 },
            { OpCode: OpCode.PutStatic },
            ..
        ]
        && _analysis[index].IncomingStack == 0
        && _isStatusField(_code[index + InitializerLength - 1].ConstantIndex)
        && !IsEnteredFromElsewhere(index);

    /// <summary>
    /// Gets whether other code branches into the initialization of the field. The two branches in it are its own.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsEnteredFromElsewhere(int index)
    {
        var count = 0;
        for (var i = index + 1; i < index + InitializerLength; i++)
            count += _code.GetIncomingBranchCount(i);

        return count > 2;
    }

    /// <summary>
    /// Replaces the initialization of the field by instructions that do nothing. The field is a constant.
    /// </summary>
    /// <param name="index"></param>
    void RemoveInitializer(int index)
    {
        var stackNode = _analysis[index].IncomingStack;
        for (var i = index; i < index + InitializerLength; i++)
        {
            Replace(i, JvmInstruction.Create(OpCode.Nop, _code[i].Offset), stackNode);

            // its own branches are gone
            if (i > index)
                _analysis[i].MergePoint = null;
        }
    }

    /// <summary>
    /// Replaces an instruction by one that leaves the stack as it is.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="instruction"></param>
    /// <param name="stackNode">The node of the topmost value on the operand stack before and after it.</param>
    void Replace(int index, in JvmInstruction instruction, int stackNode)
    {
        _code.Replace(index, instruction);

        ref var state = ref _analysis[index];
        state.IncomingStack = stackNode;
        state.OutgoingStack = stackNode;
        state.ConversionCount = 0;
    }

}
