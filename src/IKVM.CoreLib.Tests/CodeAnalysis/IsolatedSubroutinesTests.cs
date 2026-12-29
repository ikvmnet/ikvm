using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// How <see cref="Subroutines"/> gives every call of a subroutine a copy of its own: code goes in, other code comes out.
/// </summary>
[TestClass]
public class IsolatedSubroutinesTests
{

    /// <summary>
    /// Gets the code with the copies.
    /// </summary>
    /// <param name="code"></param>
    /// <returns></returns>
    static JvmCode Inline(JvmCode code) => Subroutines.Inline(code, new JvmCodeBuilder());

    /// <summary>
    /// Each copy stands directly after its call, and returns to the instruction after that. The original code stays as it was.
    /// </summary>
    [TestMethod]
    public void EveryCallHasItsOwnCopy()
    {
        var code = new TestCode()
            .AddBranch(OpCode.Jsr, 3)      // 0
            .AddBranch(OpCode.Jsr, 3)      // 1
            .Add(OpCode.Return)            // 2
            .AddLocal(OpCode.Astore, 1)    // 3
            .AddLocal(OpCode.Ret, 1)       // 4
            .ToCode();

        var result = Inline(code);

        TestCode.GetInstructions(result).Should().Equal("Jsr 1", "Astore 1", "Ret 1", "Jsr 4", "Astore 1", "Ret 1", "Return");
        result[0].SubroutineReturnTarget.Should().Be(3);
        result[3].SubroutineReturnTarget.Should().Be(6);
        TestCode.GetInstructions(code).Should().Equal("Jsr 3", "Jsr 3", "Return", "Astore 1", "Ret 1");
    }

    /// <summary>
    /// A subroutine that ends with a return of the method is only branched to.
    /// </summary>
    [TestMethod]
    public void SubroutineThatDoesntReturnIsntCopied()
    {
        var code = new TestCode()
            .AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifeq, 3)    // 0
            .AddBranch(OpCode.Jsr, 4)                               // 2
            .AddBranch(OpCode.Jsr, 4)                               // 3
            .Add(OpCode.Pop, OpCode.Return)                         // 4
            .ToCode();

        var result = Inline(code);

        TestCode.GetInstructions(result).Should().Equal("Iload 0", "Ifeq 3", "Jsr 4", "Jsr 4", "Pop", "Return");
        result[2].SubroutineReturnTarget.Should().Be(0);
    }

    /// <summary>
    /// What protects an instruction of a subroutine protects it in every copy.
    /// </summary>
    [TestMethod]
    public void CopiesKeepTheirExceptionHandler()
    {
        var code = new TestCode()
            .AddBranch(OpCode.Jsr, 3)      // 0
            .AddBranch(OpCode.Jsr, 3)      // 1
            .Add(OpCode.Return)            // 2
            .AddLocal(OpCode.Astore, 1)    // 3
            .Add(OpCode.Nop)               // 4
            .AddLocal(OpCode.Ret, 1)       // 5
            .Add(OpCode.Athrow)            // 6
            .Catch(4, 5, 6)
            .ToCode();

        var result = Inline(code);

        TestCode.GetInstructions(result).Should().Equal("Jsr 1", "Astore 1", "Nop", "Ret 1", "Athrow", "Jsr 6", "Astore 1", "Nop", "Ret 1", "Athrow", "Return");
        result.ExceptionTable.ToArray().Should().Equal(new JvmExceptionTableEntry(2, 3, 4, default), new JvmExceptionTableEntry(7, 8, 9, default));
    }

    /// <summary>
    /// A try block contains both calls of a subroutine and the subroutine itself. It protects the copies, too, and one entry is enough for all of them. The
    /// entry for the instruction in the subroutine comes first, as before.
    /// </summary>
    [TestMethod]
    public void EntryAroundSubroutineStaysOne()
    {
        var failure = new ClassConstantHandle(1);
        var code = new TestCode()
            .AddBranch(OpCode.Jsr, 3).AddBranch(OpCode.Jsr, 3).Add(OpCode.Return)                      // 0
            .AddLocal(OpCode.Astore, 1).Add(OpCode.Nop).AddLocal(OpCode.Ret, 1)                        // 3
            .Add(OpCode.Athrow)                                                                        // 6
            .Add(OpCode.Athrow)                                                                        // 7
            .Catch(4, 5, 6, failure)
            .Catch(0, 6, 7)
            .ToCode();

        var result = Inline(code);

        TestCode.GetInstructions(result).Should().Equal("Jsr 1", "Astore 1", "Nop", "Ret 1", "Athrow", "Jsr 6", "Astore 1", "Nop", "Ret 1", "Athrow", "Return", "Athrow");
        result.ExceptionTable.ToArray().Should().Equal(
            new JvmExceptionTableEntry(2, 3, 4, failure),
            new JvmExceptionTableEntry(7, 8, 9, failure),
            new JvmExceptionTableEntry(0, 4, 11, default),
            new JvmExceptionTableEntry(5, 9, 11, default),
            new JvmExceptionTableEntry(10, 11, 11, default));
    }

    /// <summary>
    /// A finally block contains two try statements with a finally block of their own, and a break leads from either of these to the same instruction. It can
    /// only be reached through the outer one, so it belongs to that.
    /// </summary>
    [TestMethod]
    public void InstructionsAfterTwoInnerSubroutinesBelongToOuterOne()
    {
        var code = new TestCode()
            .AddBranch(OpCode.Jsr, 2).Add(OpCode.Return)                                                                 // 0
            .AddLocal(OpCode.Astore, 1).AddBranch(OpCode.Jsr, 6).AddBranch(OpCode.Jsr, 10).AddBranch(OpCode.Goto, 4)    // 2
            .AddLocal(OpCode.Astore, 2).AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifne, 14).AddLocal(OpCode.Ret, 2)    // 6
            .AddLocal(OpCode.Astore, 3).AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifne, 14).AddLocal(OpCode.Ret, 3)    // 10
            .AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifne, 3).AddLocal(OpCode.Ret, 1)                                // 14
            .ToCode();

        TestCode.GetInstructions(Inline(code)).Should().Equal(
            "Jsr 1",
            "Astore 1",
            "Jsr 3", "Astore 2", "Iload 0", "Ifne 13", "Ret 2",
            "Jsr 8", "Astore 3", "Iload 0", "Ifne 13", "Ret 3",
            "Goto 7",
            "Iload 0", "Ifne 2", "Ret 1",
            "Return");
    }

    /// <summary>
    /// The outer subroutine is called twice, so the inner one is copied twice, too.
    /// </summary>
    [TestMethod]
    public void CopiesOfInnerSubroutine()
    {
        var code = new TestCode()
            .AddBranch(OpCode.Jsr, 3).AddBranch(OpCode.Jsr, 3).Add(OpCode.Return)                      // 0
            .AddLocal(OpCode.Astore, 1).AddBranch(OpCode.Jsr, 6).AddLocal(OpCode.Ret, 1)               // 3
            .AddLocal(OpCode.Astore, 2).Add(OpCode.Nop).AddLocal(OpCode.Ret, 2)                        // 6
            .ToCode();

        TestCode.GetInstructions(Inline(code)).Should().Equal(
            "Jsr 1", "Astore 1", "Jsr 3", "Astore 2", "Nop", "Ret 2", "Ret 1",
            "Jsr 8", "Astore 1", "Jsr 10", "Astore 2", "Nop", "Ret 2", "Ret 1",
            "Return");
    }

    /// <summary>
    /// A finally block contains a break out of the statement around it. The instructions after that statement can also be reached without the subroutine, so
    /// there is only one copy of them.
    /// </summary>
    [TestMethod]
    public void BreakOutOfSubroutine()
    {
        var code = new TestCode()
            .AddBranch(OpCode.Jsr, 3).AddBranch(OpCode.Jsr, 3).AddBranch(OpCode.Goto, 7)                                 // 0
            .AddLocal(OpCode.Astore, 1).AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifne, 7).AddLocal(OpCode.Ret, 1)      // 3
            .Add(OpCode.Nop, OpCode.Return)                                                                              // 7
            .ToCode();

        TestCode.GetInstructions(Inline(code)).Should().Equal(
            "Jsr 1", "Astore 1", "Iload 0", "Ifne 11", "Ret 1",
            "Jsr 6", "Astore 1", "Iload 0", "Ifne 11", "Ret 1",
            "Goto 11",
            "Nop", "Return");
    }

    /// <summary>
    /// A subroutine drops its address, or it stores it and a ret for the same local variable can follow.
    /// </summary>
    [TestMethod]
    public void OnlySubroutineWithRetReturns()
    {
        var code = new TestCode()
            .AddBranch(OpCode.Jsr, 3)                              // 0
            .AddBranch(OpCode.Jsr, 5)                              // 1
            .Add(OpCode.Return)                                    // 2
            .AddLocal(OpCode.Astore, 1).AddLocal(OpCode.Ret, 1)    // 3
            .Add(OpCode.Pop, OpCode.Return)                        // 5
            .ToCode();

        var isReturning = ReturningSubroutines.Find(code);

        Enumerable.Range(0, isReturning.Length).Where(i => isReturning[i]).Should().Equal(3);
    }

}
