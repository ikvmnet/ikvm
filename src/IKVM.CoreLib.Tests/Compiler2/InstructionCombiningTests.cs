using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Several instructions of the Java code for which .NET has fewer or better ones.
/// </summary>
[TestClass]
public class InstructionCombiningTests : CompilerTestBase
{

    /// <summary>
    /// The branch compares the numbers itself. The unsigned one is also taken for a NaN.
    /// </summary>
    [TestMethod]
    public void FloatingPointComparisonWithBranch()
    {
        Compile("(DD)I", code =>
        {
            var no = code.DefineLabel();

            code.Dload0().Dload2().Dcmpg().Ifge(no);
            code.Iconst1().Ireturn();
            code.MarkLabel(no);
            code.Iconst0().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "bge.un L0",
            "ldc.i4 1",
            "ret",
            "L0:",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// <c>if (a == b)</c>. The branch is taken for unequal numbers, and also for a NaN, because ceq pushes 0 for that.
    /// </summary>
    [TestMethod]
    public void UnequalFloatingPointNumbersWithBranch()
    {
        Compile("(DD)I", code =>
        {
            var no = code.DefineLabel();

            code.Dload0().Dload2().Dcmpl().Ifne(no);
            code.Iconst1().Ireturn();
            code.MarkLabel(no);
            code.Iconst0().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ceq",
            "brfalse L0",
            "ldc.i4 1",
            "ret",
            "L0:",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// <c>bytes[i] &amp; 255</c>
    /// </summary>
    [TestMethod]
    public void UnsignedByte()
    {
        Compile("([BI)I", code => code.Aload0().Iload1().Baload().Sipush(255).Iand().Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldelem.u1",
            "ret");
    }

    /// <summary>
    /// <c>bytes[i] &amp; 255L</c>
    /// </summary>
    [TestMethod]
    public void UnsignedByteAsLong()
    {
        Compile("([BI)J", code => code.Aload0().Iload1().Baload().I2l().Ldc2W(Long(255)).Land().Lreturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldelem.u1",
            "conv.i8",
            "ret");
    }

    /// <summary>
    /// The exception gets its stack trace when it is thrown, so the constructor needn't look for one.
    /// </summary>
    [TestMethod]
    public void NewExceptionIsThrownAtOnce()
    {
        Compile("()V", code => code
            .New(Class("java/lang/RuntimeException")).Dup().InvokeSpecial(Method("java/lang/RuntimeException", "<init>", "()V")).Athrow()).Cil.Should().Equal(
            "call SuppressFillInStackTrace",
            "newobj JavaRuntimeException",
            "throw");
    }

    /// <summary>
    /// <c>if (x instanceof Circle)</c>
    /// </summary>
    [TestMethod]
    public void InstanceOfWithBranch()
    {
        Compile("(Ljava/lang/Object;)I", code =>
        {
            var no = code.DefineLabel();

            code.Aload0().InstanceOf(Class("Circle")).Ifeq(no);
            code.Iconst1().Ireturn();
            code.MarkLabel(no);
            code.Iconst0().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "isinst Circle",
            "brfalse L0",
            "ldc.i4 1",
            "ret",
            "L0:",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// <c>if (!(x instanceof Circle))</c>
    /// </summary>
    [TestMethod]
    public void NegatedInstanceOfWithBranch()
    {
        Compile("(Ljava/lang/Object;)Z", code =>
        {
            var no = code.DefineLabel();
            var end = code.DefineLabel();

            code.Aload0().InstanceOf(Class("Circle")).Ifne(no);
            code.Iconst1().Goto(end);
            code.MarkLabel(no);
            code.Iconst0();
            code.MarkLabel(end);
            code.Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "isinst Circle",
            "ldnull",
            "ceq",
            "ret");
    }

    /// <summary>
    /// <c>return a &lt; b;</c> javac writes a branch and two constants, .NET has an instruction for it.
    /// </summary>
    [TestMethod]
    public void ComparisonAsValue()
    {
        Compile("(II)Z", code =>
        {
            var no = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Iload1().IfIcmpge(no);
            code.Iconst1().Goto(end);
            code.MarkLabel(no);
            code.Iconst0();
            code.MarkLabel(end);
            code.Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "clt",
            "ret");
    }

    /// <summary>
    /// <c>return !(a &lt;= b);</c> is also true if one of them is a NaN.
    /// </summary>
    [TestMethod]
    public void NegatedFloatingPointComparisonAsValue()
    {
        Compile("(DD)Z", code =>
        {
            var no = code.DefineLabel();
            var end = code.DefineLabel();

            code.Dload0().Dload2().Dcmpg().Ifle(no);
            code.Iconst1().Goto(end);
            code.MarkLabel(no);
            code.Iconst0();
            code.MarkLabel(end);
            code.Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "cgt.un",
            "ret");
    }

    /// <summary>
    /// <c>return a &amp;&amp; b;</c> The 0 is used by both conditions, so the second one doesn't become a value.
    /// </summary>
    [TestMethod]
    public void SharedConstantOfCondition()
    {
        Compile("(II)Z", code =>
        {
            var no = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifeq(no);
            code.Iload1().Ifeq(no);
            code.Iconst1().Goto(end);
            code.MarkLabel(no);
            code.Iconst0();
            code.MarkLabel(end);
            code.Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldarg 1",
            "brfalse L0",
            "ldc.i4 1",
            "br L1",
            "L0:",
            "ldc.i4 0",
            "L1:",
            "ret");
    }

    /// <summary>
    /// The arguments below it stay on the evaluation stack.
    /// </summary>
    [TestMethod]
    public void ComparisonAsLastArgument()
    {
        Compile("(LBox;Ljava/lang/String;I)V", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Aload0().Aload1().Iload2().Iconst3().IfIcmpne(a);
            code.Iconst1().Goto(b);
            code.MarkLabel(a);
            code.Iconst0();
            code.MarkLabel(b);
            code.InvokeVirtual(Method("Box", "set", "(Ljava/lang/String;Z)V"));
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldarg 2",
            "ldc.i4 3",
            "ceq",
            "callvirt Box.set",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Two comparisons that become values are combined by an instruction.
    /// </summary>
    [TestMethod]
    public void CombinedConditions()
    {
        Compile("(II)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.Iload0().Ifne(a);
            code.Iconst1().Goto(b);
            code.MarkLabel(a);
            code.Iconst0();
            code.MarkLabel(b);
            code.Iload1().Ifge(c);
            code.Iconst1().Goto(d);
            code.MarkLabel(c);
            code.Iconst0();
            code.MarkLabel(d);
            code.Iand().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 0",
            "ceq",
            "ldarg 1",
            "ldc.i4 0",
            "clt",
            "and",
            "ret");
    }

    /// <summary>
    /// The value of a comparison is returned from inside of a try block.
    /// </summary>
    [TestMethod]
    public void ComparisonAsResultOfTryBlock()
    {
        Compile("(II)I", (code, method) =>
        {
            var s = code.DefineLabel();
            var a = code.DefineLabel();
            var e = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(s);
            code.Iload0().Iload1().IfIcmpge(a);
            code.Iconst1().Goto(e);
            code.MarkLabel(a);
            code.Iconst0();
            code.MarkLabel(e);
            code.Ireturn();
            code.MarkLabel(h);
            code.Pop();
            code.Iconst2().Ireturn();
            method.Catch(s, e, h, "java/lang/Exception");
        }).Cil.Should().Equal(
            "try",
            "ldarg 0",
            "ldarg 1",
            "clt",
            "stloc 0",
            "leave L0",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L1",
            "rethrow",
            "L1:",
            "pop",
            "leave L2",
            "end",
            "L0:",
            "ldloc 0",
            "ret",
            "L2:",
            "ldc.i4 2",
            "ret");
    }

    /// <summary>
    /// One path has the value of a comparison, another one a different value.
    /// </summary>
    [TestMethod]
    public void ComparisonOrOtherValue()
    {
        Compile("(II)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Iload1().Iload0().Ifeq(c);
            code.Iload0().Iload1().IfIcmpge(a);
            code.Iconst1().Goto(b);
            code.MarkLabel(a);
            code.Iconst0();
            code.MarkLabel(b);
            code.Iadd().Ireturn();
            code.MarkLabel(c);
            code.Iconst5().Goto(b);
        }).Cil.Should().Equal(
            "ldarg 1",
            "ldarg 0",
            "brfalse L0",
            "ldarg 0",
            "ldarg 1",
            "clt",
            "stloc 0",
            "stloc 1",
            "L1:",
            "ldloc 1",
            "ldloc 0",
            "add",
            "ret",
            "L0:",
            "ldc.i4 5",
            "stloc 0",
            "stloc 1",
            "br L1");
    }

    /// <summary>
    /// Something further down branches to one of the constants.
    /// </summary>
    [TestMethod]
    public void BranchToConstant()
    {
        Compile("(I)Z", code =>
        {
            var no = code.DefineLabel();
            var end = code.DefineLabel();
            var back = code.DefineLabel();

            code.Iload0().Ifeq(no);
            code.Iconst1().Goto(end);
            code.MarkLabel(no);
            code.Iconst0();
            code.MarkLabel(end);
            code.Iload0().Ifeq(back);
            code.Ireturn();
            code.MarkLabel(back);
            code.Pop();
            code.Iinc(0, 1);
            code.Goto(no);
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldc.i4 1",
            "br L1",
            "L0:",
            "ldc.i4 0",
            "L1:",
            "ldarg 0",
            "brfalse L2",
            "ret",
            "L2:",
            "pop",
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "starg 0",
            "br L0");
    }

    /// <summary>
    /// Something branches between the instructions, so they stay apart.
    /// </summary>
    [TestMethod]
    public void BranchIntoPattern()
    {
        Compile("([BI)I", code =>
        {
            var middle = code.DefineLabel();

            code.Iconst5().Iload1().Ifne(middle);
            code.Pop();
            code.Aload0().Iload1().Baload();
            code.MarkLabel(middle);
            code.Sipush(255).Iand().Ireturn();
        }).Cil.Should().Equal(
            "ldc.i4 5",
            "ldarg 1",
            "brtrue L0",
            "pop",
            "ldarg 0",
            "ldarg 1",
            "ldelem.i1",
            "L0:",
            "ldc.i4 255",
            "and",
            "ret");
    }

    /// <summary>
    /// Something branches to the branch after lcmp.
    /// </summary>
    [TestMethod]
    public void BranchToSecondInstruction()
    {
        Compile("(JJI)I", code =>
        {
            var test = code.DefineLabel();
            var same = code.DefineLabel();

            code.Lload0().Lload2().Lcmp();
            code.MarkLabel(test);
            code.Ifeq(same);
            code.Iconst0().Ireturn();
            code.MarkLabel(same);
            code.Iload(4).Goto(test);
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "stloc 0",
            "stloc 1",
            "ldloc 1",
            "ldloc 0",
            "cgt",
            "ldloc 1",
            "ldloc 0",
            "clt",
            "sub",
            "stloc 2",
            "L0:",
            "ldloc 2",
            "brfalse L1",
            "ldc.i4 0",
            "ret",
            "L1:",
            "ldarg 2",
            "stloc 2",
            "br L0");
    }

    /// <summary>
    /// If the argument isn't a Shape, an IncompatibleClassChangeError is thrown instead, and that one needs its stack trace.
    /// </summary>
    [TestMethod]
    public void NewExceptionWithUncertainArgument()
    {
        Compile("(Ljava/lang/Object;)V", code => code
            .New(Class("Failure")).Dup().Aload0().InvokeSpecial(Method("Failure", "<init>", "(LShape;)V")).Athrow()).Cil.Should().Equal(
            "ldarg 0",
            "call AssertType<Shape>",
            "call SuppressFillInStackTrace",
            "newobj Failure",
            "throw");
    }

}
