using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// How <see cref="Assertions"/> takes the assertions out of the code of a method.
/// </summary>
[TestClass]
public class IsolatedAssertionsTests
{

    /// <summary>
    /// The constant that names $assertionsDisabled. Nothing asks what it is.
    /// </summary>
    const int StatusConstant = 1;

    /// <summary>
    /// <c>if (!$assertionsDisabled &amp;&amp; ...)</c>: a goto skips the whole condition. The original code stays as it was.
    /// </summary>
    [TestMethod]
    public void ConditionBecomesGoto()
    {
        var code = new TestCode().AddConstant(OpCode.GetStatic, StatusConstant).AddBranch(OpCode.Ifne, 3).Add(OpCode.Return, OpCode.Return).ToCode();
        var states = TestCode.GetStates(code);
        states[0].OutgoingStackTop = states[1].IncomingStackTop = 1;

        var result = Assertions.Remove(code, states, [0]);

        TestCode.GetInstructions(result).Should().Equal("Goto 3", "Ifne 3", "Return", "Return");
        states[0].OutgoingStackTop.Should().Be(0);
        TestCode.GetInstructions(code).Should().Equal("GetStatic", "Ifne 3", "Return", "Return");
    }

    /// <summary>
    /// <c>$assertionsDisabled = !C.class.desiredAssertionStatus();</c> isn't executed any more. Its two branches are gone with it, so there are no
    /// merge points.
    /// </summary>
    [TestMethod]
    public void InitializationIsRemoved()
    {
        var code = new TestCode()
            .AddUnresolvedConstant(ConstantKind.Class, 2).AddConstant(OpCode.InvokeVirtual, 3).AddBranch(OpCode.Ifne, 5)    // 0
            .AddInt32(1).AddBranch(OpCode.Goto, 6)                                                                          // 3
            .AddInt32(0)                                                                                                    // 5
            .AddConstant(OpCode.PutStatic, StatusConstant)                                                                  // 6
            .Add(OpCode.Return)                                                                                             // 7
            .ToCode();
        var states = TestCode.GetStates(code);
        (states[5].MergePointNumber, states[6].MergePointNumber) = (1, 2);

        var result = Assertions.Remove(code, states, [6]);

        TestCode.GetInstructions(result).Should().Equal(Enumerable.Repeat("Nop", 7).Append("Return"));
        states.Select(i => i.MergePointNumber).Should().OnlyContain(i => i == MergePoint.None);
    }

    /// <summary>
    /// Code that reads the field for another reason goes on reading it.
    /// </summary>
    [TestMethod]
    public void OtherAccessStays()
    {
        var code = new TestCode().AddConstant(OpCode.GetStatic, StatusConstant).Add(OpCode.Ireturn).ToCode();

        TestCode.GetInstructions(Assertions.Remove(code, TestCode.GetStates(code), [0])).Should().Equal("GetStatic", "Ireturn");
    }

}
