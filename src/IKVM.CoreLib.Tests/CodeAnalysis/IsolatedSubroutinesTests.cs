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
    static JvmCode Inline(JvmCode code)
    {
        using var builder = new JvmCodeBuilder();
        return Subroutines.Inline(code, builder);
    }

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
        result.ExceptionTable.ToArray().Should().Equal(new JvmExceptionTableEntry(2, 3, 4, 0), new JvmExceptionTableEntry(7, 8, 9, 0));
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
