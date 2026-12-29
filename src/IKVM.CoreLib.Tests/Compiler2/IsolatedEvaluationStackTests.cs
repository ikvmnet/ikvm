using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Where <see cref="EvaluationStack"/> says that the evaluation stack of .NET has to be empty.
/// </summary>
[TestClass]
public class IsolatedEvaluationStackTests
{

    /// <summary>
    /// Finds out whether the evaluation stack has to be empty at the only merge point of a method. Every instruction leaves a value there.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="index">The index of the instruction with the merge point.</param>
    /// <param name="hasUnusableValue">Whether the value can't be used at the merge point.</param>
    /// <returns></returns>
    static bool MustBeEmpty(JvmCode code, int index, bool hasUnusableValue = false)
    {
        var states = TestCode.GetStates(code);
        states[index].MergePointNumber = 1;
        for (var i = 0; i < states.Length; i++)
            states[i].OutgoingStackTop = 1;

        var mergePoint = new MergePoint { Number = 1, InstructionIndex = index, StackCount = 1, HasUnusableStackValue = hasUnusableValue };
        using var buffers = new LayoutBuffers();
        var blocks = TryBlocks.Create(code, states, TryBlocks.FindBranches(code, states, buffers.Branches), [], buffers);
        return EvaluationStack.FindEmptyMergePoints(code, states, [mergePoint], blocks)[1];
    }

    /// <summary>
    /// Both paths come from above, so the value can stay on the stack.
    /// </summary>
    [TestMethod]
    public void BranchForwards()
    {
        MustBeEmpty(new TestCode().AddBranch(OpCode.Ifeq, 2).Add(OpCode.Nop, OpCode.Return).ToCode(), index: 2).Should().BeFalse();
    }

    /// <summary>
    /// The value has to be in a variable if a loop begins with it.
    /// </summary>
    [TestMethod]
    public void BranchBackwards()
    {
        MustBeEmpty(new TestCode().Add(OpCode.Nop, OpCode.Nop).AddBranch(OpCode.Ifeq, 1).Add(OpCode.Return).ToCode(), index: 1).Should().BeTrue();
    }

    /// <summary>
    /// A try block begins with an empty stack.
    /// </summary>
    [TestMethod]
    public void BeginningOfTryBlock()
    {
        MustBeEmpty(new TestCode().AddBranch(OpCode.Ifeq, 2).Add(OpCode.Nop, OpCode.Nop, OpCode.Return, OpCode.Athrow).Catch(2, 3, 4).ToCode(), index: 2).Should().BeTrue();
    }

    /// <summary>
    /// The type of a value that can't be used depends on the path, and .NET doesn't let such values meet on the stack.
    /// </summary>
    [TestMethod]
    public void UnusableValue()
    {
        MustBeEmpty(new TestCode().AddBranch(OpCode.Ifeq, 2).Add(OpCode.Nop, OpCode.Return).ToCode(), index: 2, hasUnusableValue: true).Should().BeTrue();
    }

}
