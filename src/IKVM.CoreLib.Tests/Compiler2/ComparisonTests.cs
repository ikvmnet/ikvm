using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Comparisons, with every branch that can follow them.
/// </summary>
[TestClass]
public class ComparisonTests : CompilerTestBase
{

    /// <summary>
    /// The instructions that compare an int with 0, and when they branch.
    /// </summary>
    static readonly (OpCode OpCode, Func<int, bool> IsTaken)[] s_branches =
    [
        (OpCode.Ifeq, i => i == 0),
        (OpCode.Ifne, i => i != 0),
        (OpCode.Iflt, i => i < 0),
        (OpCode.Ifge, i => i >= 0),
        (OpCode.Ifgt, i => i > 0),
        (OpCode.Ifle, i => i <= 0),
    ];

    /// <summary>
    /// Longs have no NaN.
    /// </summary>
    [TestMethod]
    public void Longs() => CheckComparison<long>(OpCode.Lcmp, "J", [-1, 0, 1, long.MinValue, long.MaxValue], (first, second) => first.CompareTo(second));

    /// <summary>
    /// The result of fcmpl and fcmpg is only different for a NaN.
    /// </summary>
    [TestMethod]
    [DataRow(OpCode.Fcmpl, -1)]
    [DataRow(OpCode.Fcmpg, 1)]
    public void Floats(OpCode opCode, int resultForNaN) => CheckComparison<float>(opCode, "F", [-1, 0, 1, float.NaN, float.PositiveInfinity], (first, second) => Compare(first, second, resultForNaN));

    /// <summary>
    /// The same for doubles.
    /// </summary>
    [TestMethod]
    [DataRow(OpCode.Dcmpl, -1)]
    [DataRow(OpCode.Dcmpg, 1)]
    public void Doubles(OpCode opCode, int resultForNaN) => CheckComparison<double>(opCode, "D", [-1, 0, 1, double.NaN, double.PositiveInfinity], (first, second) => Compare(first, second, resultForNaN));

    /// <summary>
    /// Gets what an instruction pushes that compares two numbers.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="resultForNaN"></param>
    /// <returns></returns>
    static int Compare(double first, double second, int resultForNaN) => double.IsNaN(first) || double.IsNaN(second) ? resultForNaN : first.CompareTo(second);

    /// <summary>
    /// Compiles methods that compare two numbers, with every branch after the comparison, and calls them with all pairs of numbers. If they return
    /// 0 and 1 the comparison is a value and needs no branch, otherwise it stays one.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="opCode"></param>
    /// <param name="type">The descriptor of the type.</param>
    /// <param name="numbers"></param>
    /// <param name="compare">Returns what the instruction pushes.</param>
    void CheckComparison<T>(OpCode opCode, string type, T[] numbers, Func<T, T, int> compare)
    {
        foreach (var (branch, isTaken) in s_branches)
        {
            foreach (var (resultIfTaken, resultIfNot) in new[] { (1, 0), (0, 1), (7, 5) })
            {
                var method = Compile($"({type}{type})I", code =>
                {
                    Load(code, type, 0);
                    Load(code, type, type == "F" ? 1 : 2);
                    code.OpCode(opCode);
                    WriteCondition(code, branch, resultIfTaken, resultIfNot);
                });

                // the numbers are compared by the branch or the value itself, not by a method that returns -1, 0 or 1
                method.Cil.Should().NotContain(i => i.StartsWith("call"));
                if (resultIfTaken + resultIfNot == 1)
                    method.Cil.Should().NotContain(i => i.EndsWith(":"));

                var function = method.CreateDelegate<Func<T, T, int>>();
                foreach (var first in numbers)
                    foreach (var second in numbers)
                        function(first, second).Should().Be(isTaken(compare(first, second)) ? resultIfTaken : resultIfNot, "of {0} and {1} with {2} and {3}", first, second, opCode, branch);
            }
        }
    }

    /// <summary>
    /// If no branch follows, the instruction pushes -1, 0 or 1.
    /// </summary>
    [TestMethod]
    public void ResultOfComparison()
    {
        var longs = Compile("(JJ)I", code => code.Lload0().Lload2().Lcmp().Ireturn()).CreateDelegate<Func<long, long, int>>();
        foreach (var (first, second) in new[] { (1L, 2L), (2L, 1L), (1L, 1L) })
            longs(first, second).Should().Be(first.CompareTo(second));

        foreach (var (opCode, resultForNaN) in new[] { (OpCode.Fcmpl, -1), (OpCode.Fcmpg, 1) })
        {
            var floats = Compile("(FF)I", code => code.Fload0().Fload1().OpCode(opCode).Ireturn()).CreateDelegate<Func<float, float, int>>();
            foreach (var (first, second) in new[] { (1F, 2F), (2F, 1F), (1F, 1F), (1F, float.NaN) })
                floats(first, second).Should().Be(Compare(first, second, resultForNaN));
        }

        foreach (var (opCode, resultForNaN) in new[] { (OpCode.Dcmpl, -1), (OpCode.Dcmpg, 1) })
        {
            var doubles = Compile("(DD)I", code => code.Dload0().Dload2().OpCode(opCode).Ireturn()).CreateDelegate<Func<double, double, int>>();
            foreach (var (first, second) in new[] { (1.0, 2.0), (2.0, 1.0), (1.0, 1.0), (1.0, double.NaN) })
                doubles(first, second).Should().Be(Compare(first, second, resultForNaN));
        }
    }

    /// <summary>
    /// An int is compared with 0.
    /// </summary>
    [TestMethod]
    public void IntWithZero()
    {
        foreach (var (branch, isTaken) in s_branches)
        {
            foreach (var (resultIfTaken, resultIfNot) in new[] { (1, 0), (0, 1), (7, 5) })
            {
                var function = Compile("(I)I", code =>
                {
                    code.Iload0();
                    WriteCondition(code, branch, resultIfTaken, resultIfNot);
                }).CreateDelegate<Func<int, int>>();

                foreach (var number in new[] { int.MinValue, -1, 0, 1, int.MaxValue })
                    function(number).Should().Be(isTaken(number) ? resultIfTaken : resultIfNot, "of {0} with {1}", number, branch);
            }
        }
    }

    /// <summary>
    /// Every condition of Java can be a value in .NET without a branch.
    /// </summary>
    /// <param name="branch"></param>
    /// <param name="type">The descriptor of the operands.</param>
    /// <param name="operandCount"></param>
    [TestMethod]
    [DataRow(OpCode.Ifeq, "I", 1)]
    [DataRow(OpCode.Ifne, "I", 1)]
    [DataRow(OpCode.Iflt, "I", 1)]
    [DataRow(OpCode.Ifge, "I", 1)]
    [DataRow(OpCode.Ifgt, "I", 1)]
    [DataRow(OpCode.Ifle, "I", 1)]
    [DataRow(OpCode.IfNull, "Ljava/lang/Object;", 1)]
    [DataRow(OpCode.IfNonNull, "Ljava/lang/Object;", 1)]
    [DataRow(OpCode.IfIcmpeq, "I", 2)]
    [DataRow(OpCode.IfIcmpne, "I", 2)]
    [DataRow(OpCode.IfIcmplt, "I", 2)]
    [DataRow(OpCode.IfIcmpge, "I", 2)]
    [DataRow(OpCode.IfIcmpgt, "I", 2)]
    [DataRow(OpCode.IfIcmple, "I", 2)]
    [DataRow(OpCode.IfAcmpeq, "Ljava/lang/Object;", 2)]
    [DataRow(OpCode.IfAcmpne, "Ljava/lang/Object;", 2)]
    public void ConditionAsValue(OpCode branch, string type, int operandCount)
    {
        Compile($"({type}{type})I", code =>
        {
            for (var i = 0; i < operandCount; i++)
                Load(code, type, i);

            WriteCondition(code, branch, 0, 1);
        }).Cil.Should().NotContain(i => i.EndsWith(":"));
    }

    /// <summary>
    /// If the branch leads to the next instruction, it does nothing. But its operands have to leave the stack.
    /// </summary>
    /// <param name="branch"></param>
    /// <param name="type">The descriptor of the operands.</param>
    /// <param name="cil"></param>
    [TestMethod]
    [DataRow(OpCode.Ifeq, "I", "ldarg 0, pop, ret")]
    [DataRow(OpCode.Ifne, "I", "ldarg 0, pop, ret")]
    [DataRow(OpCode.Iflt, "I", "ldarg 0, pop, ret")]
    [DataRow(OpCode.Ifge, "I", "ldarg 0, pop, ret")]
    [DataRow(OpCode.Ifgt, "I", "ldarg 0, pop, ret")]
    [DataRow(OpCode.Ifle, "I", "ldarg 0, pop, ret")]
    [DataRow(OpCode.IfNull, "Ljava/lang/Object;", "ldarg 0, pop, ret")]
    [DataRow(OpCode.IfNonNull, "Ljava/lang/Object;", "ldarg 0, pop, ret")]
    [DataRow(OpCode.IfIcmpeq, "I", "ldarg 0, ldarg 1, pop, pop, ret")]
    [DataRow(OpCode.IfIcmpne, "I", "ldarg 0, ldarg 1, pop, pop, ret")]
    [DataRow(OpCode.IfIcmplt, "I", "ldarg 0, ldarg 1, pop, pop, ret")]
    [DataRow(OpCode.IfIcmpge, "I", "ldarg 0, ldarg 1, pop, pop, ret")]
    [DataRow(OpCode.IfIcmpgt, "I", "ldarg 0, ldarg 1, pop, pop, ret")]
    [DataRow(OpCode.IfIcmple, "I", "ldarg 0, ldarg 1, pop, pop, ret")]
    [DataRow(OpCode.IfAcmpeq, "Ljava/lang/Object;", "ldarg 0, ldarg 1, pop, pop, ret")]
    [DataRow(OpCode.IfAcmpne, "Ljava/lang/Object;", "ldarg 0, ldarg 1, pop, pop, ret")]
    public void BranchToNextInstruction(OpCode branch, string type, string cil)
    {
        Compile($"({type}{type})V", code =>
        {
            var next = code.DefineLabel();

            Load(code, type, 0);
            if (branch is >= OpCode.IfIcmpeq and <= OpCode.IfAcmpne)
                Load(code, type, 1);

            WriteBranch(code, branch, next);
            code.MarkLabel(next).Return();
        }).Cil.Should().Equal(cil.Split([", "], StringSplitOptions.None));
    }

    /// <summary>
    /// Neither does a branch after a comparison of two numbers.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="type">The descriptor of the numbers.</param>
    [TestMethod]
    [DataRow(OpCode.Lcmp, "J")]
    [DataRow(OpCode.Fcmpl, "F")]
    [DataRow(OpCode.Fcmpg, "F")]
    [DataRow(OpCode.Dcmpl, "D")]
    [DataRow(OpCode.Dcmpg, "D")]
    public void ComparisonAndBranchToNextInstruction(OpCode opCode, string type)
    {
        foreach (var (branch, _) in s_branches)
        {
            Compile($"({type})V", code =>
            {
                var next = code.DefineLabel();

                Load(code, type, 0);
                Load(code, type, 0);
                code.OpCode(opCode);
                WriteBranch(code, branch, next);
                code.MarkLabel(next).Return();
            }).Cil.Should().Equal("ldarg 0", "ldarg 0", "pop", "pop", "ret");
        }
    }

    /// <summary>
    /// Writes a branch, and the return of one of two constants.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="branch"></param>
    /// <param name="resultIfTaken"></param>
    /// <param name="resultIfNot"></param>
    static void WriteCondition(CodeBuilder code, OpCode branch, int resultIfTaken, int resultIfNot)
    {
        var taken = code.DefineLabel();
        var end = code.DefineLabel();

        WriteBranch(code, branch, taken);
        code.Bipush((sbyte)resultIfNot).Goto(end);
        code.MarkLabel(taken).Bipush((sbyte)resultIfTaken);
        code.MarkLabel(end).Ireturn();
    }

    /// <summary>
    /// Writes a branch.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="branch"></param>
    /// <param name="target"></param>
    static void WriteBranch(CodeBuilder code, OpCode branch, LabelHandle target)
    {
        var offset = code.Offset;
        code.OpCode(branch).Label(target, false, offset);
    }

    /// <summary>
    /// Writes the load of a local variable.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="type">The descriptor of its type.</param>
    /// <param name="index"></param>
    /// <returns></returns>
    static CodeBuilder Load(CodeBuilder code, string type, int index) => type switch
    {
        "I" => code.LoadLocalInteger((ushort)index),
        "J" => code.LoadLocalLong((ushort)index),
        "F" => code.LoadLocalFloat((ushort)index),
        "D" => code.LoadLocalDouble((ushort)index),
        _ => code.LoadLocalReference((ushort)index),
    };

}
