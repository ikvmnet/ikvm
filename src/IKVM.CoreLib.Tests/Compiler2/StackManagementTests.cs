using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// The instructions that only rearrange the values on the operand stack.
/// </summary>
[TestClass]
public class StackManagementTests : CompilerTestBase
{

    /// <summary>
    /// The instructions count in units of the operand stack, and a long takes two of them. Every letter is a value: a small one an int, a large one a
    /// long. The last one is on top of the stack.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="before">The values that the instruction finds on the stack.</param>
    /// <param name="after">The values that it leaves there.</param>
    [TestMethod]
    [DataRow(OpCode.Pop, "ab", "a")]
    [DataRow(OpCode.Pop2, "abc", "a")]
    [DataRow(OpCode.Pop2, "aB", "a")]
    [DataRow(OpCode.Dup, "a", "aa")]
    [DataRow(OpCode.DupX1, "ab", "bab")]
    [DataRow(OpCode.DupX2, "abc", "cabc")]
    [DataRow(OpCode.DupX2, "Ab", "bAb")]
    [DataRow(OpCode.Dup2, "ab", "abab")]
    [DataRow(OpCode.Dup2, "A", "AA")]
    [DataRow(OpCode.Dup2X1, "abc", "bcabc")]
    [DataRow(OpCode.Dup2X1, "aB", "BaB")]
    [DataRow(OpCode.Dup2X2, "abcd", "cdabcd")]
    [DataRow(OpCode.Dup2X2, "Abc", "bcAbc")]
    [DataRow(OpCode.Dup2X2, "abC", "CabC")]
    [DataRow(OpCode.Dup2X2, "AB", "BAB")]
    [DataRow(OpCode.Swap, "ab", "ba")]
    public void EveryForm(OpCode opCode, string before, string after)
    {
        var method = Compile("(IJ)V", code =>
        {
            // push the letters. The additions keep the values from being constants, which would simply be pushed again
            foreach (var letter in before)
            {
                if (char.IsLower(letter))
                    code.Iload0().Bipush((sbyte)letter).Iadd();
                else
                    code.Lload1().Ldc2W(Long(letter)).Ladd();
            }

            code.OpCode(opCode);

            // pop them again
            foreach (var letter in after.Reverse())
            {
                if (char.IsUpper(letter))
                    code.L2i();

                code.InvokeStatic(Method("Lib", "use", "(I)V"));
            }

            code.Return();
        }).CreateDelegate<Action<int, long>>();

        method(0, 0);
        Lib.Said.Should().Equal(after.Reverse().Select(i => ((int)i).ToString()));
    }

    /// <summary>
    /// However often the values are swapped, two local variables are enough.
    /// </summary>
    [TestMethod]
    public void ManySwaps()
    {
        var method = Compile("(II)I", code =>
        {
            code.Iload0().Iload1();
            for (var i = 0; i < 40001; i++)
                code.Swap();

            code.Isub().Ireturn();
        });

        method.Locals.Count.Should().Be(2);
        method.CreateDelegate<Func<int, int, int>>()(5, 3).Should().Be(-2);
    }

}
