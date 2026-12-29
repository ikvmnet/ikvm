using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Which instructions of a method can be executed, asked of <see cref="Reachability"/> alone.
/// </summary>
[TestClass]
public class IsolatedReachabilityTests
{

    /// <summary>
    /// Gets the indexes of the instructions that can be executed.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="returningSubroutines">The indexes of the first instructions of the subroutines that return.</param>
    /// <returns></returns>
    static int[] Find(JvmCode code, params int[] returningSubroutines)
    {
        var isReachable = new bool[code.Count + 1];
        var isReturning = new bool[code.Count + 1];
        foreach (var index in returningSubroutines)
            isReturning[index] = true;

        var stepCount = 0L;
        Reachability.Find(code, start: 0, isReachable, ref stepCount, isReturning);
        return Enumerable.Range(0, isReachable.Length).Where(i => isReachable[i]).ToArray();
    }

    /// <summary>
    /// After a return only a branch leads on.
    /// </summary>
    [TestMethod]
    public void BranchOverUnreachableInstruction()
    {
        var code = new TestCode().AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifeq, 4).Add(OpCode.Return, OpCode.Nop, OpCode.Return).ToCode();

        Find(code).Should().Equal(0, 1, 2, 4);
    }

    /// <summary>
    /// The first handler can only be executed because the second one can: that branches into the instructions that the first one protects.
    /// </summary>
    [TestMethod]
    public void HandlerThatLeadsToAnotherOne()
    {
        var code = new TestCode()
            .Add(OpCode.Nop, OpCode.Return)               // 0
            .Add(OpCode.Nop, OpCode.Return)               // 2
            .Add(OpCode.Pop).AddBranch(OpCode.Goto, 2)    // 4
            .Add(OpCode.Athrow)                           // 6
            .Catch(2, 3, 6)
            .Catch(0, 1, 4)
            .ToCode();

        Find(code).Should().Equal(0, 1, 2, 3, 4, 5, 6);
    }

    /// <summary>
    /// A handler for instructions that can't be executed can't be, either.
    /// </summary>
    [TestMethod]
    public void HandlerOfUnreachableInstructions()
    {
        var code = new TestCode().Add(OpCode.Return, OpCode.Nop, OpCode.Return, OpCode.Athrow).Catch(1, 2, 3).ToCode();

        Find(code).Should().Equal(0);
    }

    /// <summary>
    /// Each handler leads to the next one, and the exception table has them in reverse order, so it takes many rounds to find them all. Every round goes
    /// over the whole table, also over the many entries whose handler was found long ago.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    public void TooManyEntriesFail()
    {
        const int HandlerCount = 1700, EntryCount = 60000, SearchCount = 1000;

        var code = new TestCode().Add(OpCode.Nop, OpCode.Return);
        for (var i = 0; i < HandlerCount; i++)
            code.Add(OpCode.Athrow);

        for (var i = 0; i < EntryCount; i++)
            code.Catch(0, 1, HandlerCount + 1);

        for (var i = 2; i <= HandlerCount; i++)
            code.Catch(i + 1, i + 2, i);

        var result = code.ToCode();
        FluentActions.Invoking(() =>
        {
            var stepCount = 0L;
            for (var i = 0; i < SearchCount; i++)
                Reachability.Find(result, start: 0, new bool[result.Count + 1], ref stepCount);
        }).Should().Throw<BytecodeVerificationException>().WithMessage("Too many exception handlers that lead to each other");
    }

    /// <summary>
    /// The instruction after jsr can only be executed if the subroutine returns.
    /// </summary>
    [TestMethod]
    public void InstructionAfterSubroutineCall()
    {
        var code = new TestCode().AddBranch(OpCode.Jsr, 2).Add(OpCode.Return).AddLocal(OpCode.Astore, 0).AddLocal(OpCode.Ret, 0).ToCode();

        Find(code, returningSubroutines: 2).Should().Equal(0, 1, 2, 3);
        Find(code).Should().Equal(0, 2, 3);
    }

    /// <summary>
    /// For a long method the search needs more memory than there is on the stack.
    /// </summary>
    [TestMethod]
    public void LongMethod()
    {
        const int Count = 1000;
        var code = new TestCode();
        for (var i = 0; i < Count; i++)
            code.AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifeq, 2 * Count);

        Find(code.Add(OpCode.Return).ToCode()).Should().HaveCount(2 * Count + 1);
    }

}
