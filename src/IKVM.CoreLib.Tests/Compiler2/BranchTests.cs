using System;
using System.Linq;

using FluentAssertions;

using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Branches, loops and merge points.
/// </summary>
[TestClass]
public class BranchTests : CompilerTestBase
{

    /// <summary>
    /// The JIT can only replace a running loop by optimized code if the evaluation stack is empty at its beginning.
    /// </summary>
    [TestMethod]
    public void LoopWithValueOnStack()
    {
        Compile("(I)I", code =>
        {
            var loop = code.DefineLabel();

            code.Bipush(7);
            code.MarkLabel(loop);
            code.Iinc(0, -1);
            code.Iload0().Ifgt(loop);
            code.Ireturn();
        }).Cil.Should().Equal(
            "ldc.i4 7",
            "stloc 0",
            "L0:",
            "ldloc 0",
            "ldarg 0",
            "ldc.i4 -1",
            "add",
            "starg 0",
            "ldarg 0",
            "ldc.i4 0",
            "ble L1",
            "stloc 0",
            "br L0",
            "L1:",
            "ret");
    }

    /// <summary>
    /// The verifier infers the types at the merge point.
    /// </summary>
    [TestMethod]
    public void MergeWithoutStackMapFrame()
    {
        Compile("(ILB;LC;)Ljava/lang/Object;", code =>
        {
            var other = code.DefineLabel();
            var both = code.DefineLabel();

            code.Iload0().Ifeq(other);
            code.Aload1().Goto(both);
            code.MarkLabel(other);
            code.Aload2();
            code.MarkLabel(both);
            code.Areturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldarg 1",
            "br L1",
            "L0:",
            "ldarg 2",
            "L1:",
            "ret");
    }

    /// <summary>
    /// The type at the beginning of the loop is only known at its end.
    /// </summary>
    [TestMethod]
    public void LoopWithoutStackMapFrame()
    {
        Compile("(LB;LC;)V", code =>
        {
            var loop = code.DefineLabel();

            code.Aload0().Astore2();
            code.MarkLabel(loop);
            code.Aload2().InvokeStatic(Method("Lib", "useA", "(LA;)V"));
            code.Aload1().Astore2();
            code.Goto(loop);
        }).Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "L0:",
            "ldloc 0",
            "call Lib.useA",
            "ldarg 1",
            "stloc 0",
            "br L0");
    }

    /// <summary>
    /// An object of another class comes from the end of the loop.
    /// </summary>
    [TestMethod]
    public void LoopThatGeneralizesType()
    {
        var method = Compile("(ILjava/lang/String;Ljava/lang/Object;)Ljava/lang/Object;", code =>
        {
            var r = code.DefineLabel();
            var q = code.DefineLabel();
            var s = code.DefineLabel();

            code.Goto(s);
            code.MarkLabel(r);
            code.Aload1().Areturn();
            code.MarkLabel(q);
            code.Iload0().Ifeq(r);
            code.Aload2().Astore1();
            code.Iinc(0, -1);
            code.Goto(q);
            code.MarkLabel(s);
            code.Aload1().InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.Goto(q);
        }).CreateDelegate<Func<int, string, object, object>>();
        method(0, "a", "b").Should().Be("a");
        Lib.Said.Should().Equal("a");
        Lib.Said.Clear();
        method(2, "a", "b").Should().Be("b");
        Lib.Said.Should().Equal("a");
        Lib.Said.Clear();
    }

    /// <summary>
    /// goto_w forwards and backwards.
    /// </summary>
    [TestMethod]
    public void WideBranches()
    {
        var method = Compile("(I)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.GotoW(b);
            code.MarkLabel(a);
            code.Iload0().Ireturn();
            code.MarkLabel(b);
            code.Iinc(0, 1);
            code.GotoW(a);
        }).CreateDelegate<Func<int, int>>();
        method(5).Should().Be(6);
    }

    /// <summary>
    /// The branch isn't written, but its operands are popped.
    /// </summary>
    [TestMethod]
    public void ComparisonThatBranchesToNextInstruction()
    {
        Compile("(II)V", code =>
        {
            var a = code.DefineLabel();

            code.Iload0().Iload1().IfIcmplt(a);
            code.MarkLabel(a);
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "pop",
            "pop",
            "ret");
    }

    /// <summary>
    /// Java drops what is below the result, .NET wants the code to do it.
    /// </summary>
    [TestMethod]
    public void ReturnWithValuesBelowResult()
    {
        Compile("(IJ)I", code => code.Lload1().Iload0().Ireturn()).Cil.Should().Equal(
            "ldarg 1",
            "ldarg 0",
            "stloc 0",
            "pop",
            "ldloc 0",
            "ret");
    }

    /// <summary>
    /// The JIT never comes to an end if a switch leads to two empty blocks that branch to each other.
    /// </summary>
    [TestMethod]
    public void CircleOfGotos()
    {
        Compile("(I)V", code =>
        {
            var a = code.DefineLabel();
            var c = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload0().TableSwitch(c, 0, [a, b, c, a]);
            code.MarkLabel(a);
            code.Nop();
            code.Goto(b);
            code.MarkLabel(c);
            code.Return();
            code.MarkLabel(b);
            code.Goto(a);
        }).Cil.Should().Equal(
            "ldarg 0",
            "switch (L0, L1, L2, L0)",
            "br L2",
            "L0:",
            "L3:",
            "br L3",
            "L2:",
            "ret",
            "L1:",
            "L4:",
            "br L4");
    }

    /// <summary>
    /// The object and the first argument stay on the evaluation stack at the merge point of the second one.
    /// </summary>
    [TestMethod]
    public void ConditionalArgument()
    {
        Compile("(LShape;II)V", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Aload0().Iload1().Iload2().Ifeq(a);
            code.Iconst5().Goto(b);
            code.MarkLabel(a);
            code.Bipush(6);
            code.MarkLabel(b);
            code.InvokeInterface(InterfaceMethod("Shape", "move", "(II)V"), 3, 0);
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldarg 2",
            "brfalse L0",
            "ldc.i4 5",
            "br L1",
            "L0:",
            "ldc.i4 6",
            "L1:",
            "callvirt Shape.move",
            "leave L2",
            "L2:",
            "ret");
    }

    /// <summary>
    /// The evaluation stack has to be empty where a branch backwards leads to (ECMA-335 III.1.7.5).
    /// </summary>
    [TestMethod]
    public void ValueOnStackAtBackwardBranch()
    {
        Compile("(I)I", code =>
        {
            var a = code.DefineLabel();

            code.Bipush(7);
            code.MarkLabel(a);
            code.Iinc(0, -1);
            code.Iload0().Ifgt(a);
            code.Ireturn();
        }).Cil.Should().Equal(
            "ldc.i4 7",
            "stloc 0",
            "L0:",
            "ldloc 0",
            "ldarg 0",
            "ldc.i4 -1",
            "add",
            "starg 0",
            "ldarg 0",
            "ldc.i4 0",
            "ble L1",
            "stloc 0",
            "br L0",
            "L1:",
            "ret");
    }

    /// <summary>
    /// Only the case that leads backwards needs instructions of its own.
    /// </summary>
    [TestMethod]
    public void ValueOnStackAtSwitch()
    {
        Compile("(I)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Bipush(7);
            code.MarkLabel(a);
            code.Iinc(0, -1);
            code.Iload0().TableSwitch(c, 0, [b, a]);
            code.MarkLabel(b);
            code.Ireturn();
            code.MarkLabel(c);
            code.Ineg().Ireturn();
        }).Cil.Should().Equal(
            "ldc.i4 7",
            "stloc 0",
            "L0:",
            "ldloc 0",
            "ldarg 0",
            "ldc.i4 -1",
            "add",
            "starg 0",
            "ldarg 0",
            "stloc 1",
            "ldloc 1",
            "ldc.i4 0",
            "beq L1",
            "ldloc 1",
            "ldc.i4 1",
            "beq L2",
            "br L3",
            "L2:",
            "stloc 0",
            "br L0",
            "L1:",
            "ret",
            "L3:",
            "neg",
            "ret");
    }

    /// <summary>
    /// 300 blocks, each of which branches to the one before it.
    /// </summary>
    [TestMethod]
    public void BlocksInReverseOrder()
    {
        const int BlockCount = 300;

        var increment = Compile("(I)I", code =>
        {
            var blocks = Enumerable.Range(0, BlockCount).Select(_ => code.DefineLabel()).ToArray();

            code.Goto(blocks[BlockCount - 1]);
            code.MarkLabel(blocks[0]).Iload0().Ireturn();
            for (var i = 1; i < BlockCount; i++)
                code.MarkLabel(blocks[i]).Iinc(0, 1).Goto(blocks[i - 1]);
        }).CreateDelegate<Func<int, int>>();

        increment(5).Should().Be(5 + BlockCount - 1);
    }

    /// <summary>
    /// The exception handler stands before its try block, and goes on even further up.
    /// </summary>
    [TestMethod]
    public void HandlerBetweenBlocksInReverseOrder()
    {
        var method = Compile("(I)I", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();
            var result = code.DefineLabel();

            code.Goto(start);
            code.MarkLabel(result).Iload1().Ireturn();
            code.MarkLabel(handler).Pop().IconstM1().Istore1().Goto(result);
            code.MarkLabel(start).Iload0().InvokeStatic(Method("Lib", "failIf", "(Z)V")).Bipush(20);
            code.MarkLabel(end).Ireturn();
            tables.Catch(start, end, handler, "java/lang/RuntimeException");
        }).CreateDelegate<Func<int, int>>();

        method(0).Should().Be(20);
        method(1).Should().Be(-1);
    }

    /// <summary>
    /// The branch leads to the next instruction, which is a loop with a value on the stack. So the value gets there in a variable, from both ways.
    /// </summary>
    [TestMethod]
    public void ConditionalBranchToNextLoop()
    {
        var method = Compile("(III)I", code =>
        {
            var loop = code.DefineLabel();

            code.Iload0().Iload1().Ifeq(loop);
            code.MarkLabel(loop).Bipush(10).Iadd().Iinc(2, -1).Iload2().Ifgt(loop).Ireturn();
        }).CreateDelegate<Func<int, int, int, int>>();

        method(1, 0, 2).Should().Be(21);
        method(1, 1, 2).Should().Be(21);
    }

    /// <summary>
    /// The nop between a goto and its target is a merge point itself. It gets another value than the target, so the goto can't fall into it.
    /// </summary>
    [TestMethod]
    public void NopBetweenGotoAndTarget()
    {
        var method = Compile("(III)I", code =>
        {
            var other = code.DefineLabel();
            var nop = code.DefineLabel();
            var target = code.DefineLabel();

            code.Iload0().Iload1().Ifeq(other).Goto(target);
            code.MarkLabel(nop).Nop();
            code.MarkLabel(target).Ireturn();
            code.MarkLabel(other).Pop().Bipush(42).Goto(nop);
        }).CreateDelegate<Func<int, int, int, int>>();

        method(1, 0, 0).Should().Be(42);
        method(1, 1, 0).Should().Be(1);
    }

    /// <summary>
    /// The same with objects of different classes and a loop, so that the nop and the target have different variables.
    /// </summary>
    [TestMethod]
    public void NopBetweenGotoAndLoop()
    {
        var method = Compile("(Ljava/lang/Object;II)Ljava/lang/Object;", code =>
        {
            var other = code.DefineLabel();
            var nop = code.DefineLabel();
            var loop = code.DefineLabel();

            code.Aload0().Iload1().Ifeq(other).Goto(loop);
            code.MarkLabel(nop).Nop();
            code.MarkLabel(loop).Iinc(2, -1).Iload2().Ifgt(loop).Areturn();
            code.MarkLabel(other).Pop().Ldc(String("text")).Goto(nop);
        }).CreateDelegate<Func<object, int, int, object>>();

        var value = new object();
        method(value, 0, 1).Should().Be("text");
        method(value, 1, 1).Should().BeSameAs(value);
        method(value, 1, 3).Should().BeSameAs(value);
    }

}
