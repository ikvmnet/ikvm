using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Subroutines, which old Java compilers wrote for finally (jsr and ret). Every call gets a copy.
/// </summary>
[TestClass]
public class SubroutineTests : CompilerTestBase
{

    /// <summary>
    /// The instructions of the subroutine follow each call.
    /// </summary>
    [TestMethod]
    public void EveryCallHasCopy()
    {
        Compile(AccessFlag.Public, "m", "(I)I", (code, _) =>
        {
            var other = code.DefineLabel();
            var close = code.DefineLabel();

            code.Iload1().Ifeq(other);
            code.Jsr(close);
            code.Iconst1().Ireturn();
            code.MarkLabel(other);
            code.Jsr(close);
            code.Iconst0().Ireturn();
            code.MarkLabel(close);
            code.Astore2();
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Ret(2);
        }).Cil.Should().Equal(
            "ldarg 1",
            "brfalse L0",
            "ldarg 0",
            "callvirt Subject.close",
            "ldc.i4 1",
            "ret",
            "L0:",
            "ldarg 0",
            "callvirt Subject.close",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// A subroutine that is called from two places, and that may throw.
    /// </summary>
    [TestMethod]
    public void SubroutineInTryBlock()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, _) =>
        {
            var sub = code.DefineLabel();
            var back = code.DefineLabel();

            code.Jsr(sub);
            code.Return();
            code.MarkLabel(sub);
            code.Astore2();
            code.Iload1().Ifeq(back);
            code.AconstNull().Athrow();
            code.MarkLabel(back);
            code.Ret(2);
        }).Cil.Should().Equal(
            "ldarg 1",
            "brfalse L0",
            "ldnull",
            "call UnmapException",
            "throw",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Every copy has the lines of the subroutine.
    /// </summary>
    [TestMethod]
    public void LinesOfEachCopy()
    {
        Settings = new() { EmitsSymbols = true };
        Compile(AccessFlag.Public, "m", "()V", (code, method) =>
        {
            var close = code.DefineLabel();

            method.Line(1);
            code.Jsr(close);
            method.Line(2);
            code.Jsr(close);
            method.Line(3);
            code.Return();
            code.MarkLabel(close);
            method.Line(7);
            code.Astore1();
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            method.Line(8);
            code.Ret(1);
        }).Cil.Should().Equal(
            "// line 1",
            "// line 7",
            "ldarg 0",
            "callvirt Subject.close",
            "// line 8",
            "// line 2",
            "// line 7",
            "ldarg 0",
            "callvirt Subject.close",
            "// line 8",
            "// line 3",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// <c>break</c> in a finally block. The code after it doesn't belong to the subroutine.
    /// </summary>
    [TestMethod]
    public void BranchOutOfSubroutine()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, _) =>
        {
            var loop = code.DefineLabel();
            var sub = code.DefineLabel();
            var end = code.DefineLabel();

            code.MarkLabel(loop);
            code.Iload1().Ifeq(end);
            code.Jsr(sub);
            code.Goto(loop);
            code.MarkLabel(sub);
            code.Astore2();
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Iload1().Iflt(end);
            code.Ret(2);
            code.MarkLabel(end);
            code.Return();
        }).Cil.Should().Equal(
            "L0:",
            "ldarg 1",
            "brfalse L1",
            "ldarg 0",
            "callvirt Subject.close",
            "ldarg 1",
            "ldc.i4 0",
            "blt L1",
            "br L0",
            "L1:",
            "ret");
    }

    /// <summary>
    /// The inner one is copied into each copy of the outer one.
    /// </summary>
    [TestMethod]
    public void SubroutineCallsSubroutine()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, _) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Jsr(a);
            code.Jsr(a);
            code.Return();
            code.MarkLabel(a);
            code.Astore1();
            code.Jsr(b);
            code.Ret(1);
            code.MarkLabel(b);
            code.Astore2();
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Ret(2);
        }).Cil.Should().Equal(
            "ldarg 0",
            "callvirt Subject.close",
            "ldarg 0",
            "callvirt Subject.close",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// A finally block contains two try statements with a finally block of their own, and a break leads from either of these to the same instruction. That
    /// can only be reached through the outer subroutine, and leads back into it.
    /// </summary>
    [TestMethod]
    public void BreakOutOfTwoInnerSubroutines()
    {
        var method = Compile("(I)I", code =>
        {
            var outer = code.DefineLabel();
            var loop = code.DefineLabel();
            var first = code.DefineLabel();
            var second = code.DefineLabel();
            var afterBreak = code.DefineLabel();

            code.Jsr(outer);
            code.Iload0().Ireturn();
            code.MarkLabel(outer).Astore1();
            code.MarkLabel(loop).Jsr(first).Jsr(second).Goto(loop);
            code.MarkLabel(first).Astore2().Iload0().Bipush(10).IfIcmpgt(afterBreak).Iinc(0, 1).Ret(2);
            code.MarkLabel(second).Astore3().Iload0().Bipush(10).IfIcmpgt(afterBreak).Iinc(0, 100).Ret(3);
            code.MarkLabel(afterBreak).Iinc(0, 1000).Iload0().Sipush(2000).IfIcmplt(loop).Ret(1);
        }).CreateDelegate<Func<int, int>>();
        method(4).Should().Be(2105);
        method(10).Should().Be(2011);
    }

    /// <summary>
    /// <c>try { try { fail(); } finally { total++; } } catch (Failure e) { say(7); }</c>, compiled for an old version of Java. The outer try block contains
    /// both copies of the finally block, and stays a single one.
    /// </summary>
    [TestMethod]
    public void TryBlockAroundSubroutine()
    {
        var method = Compile("()V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var normalEnd = code.DefineLabel();
            var handler = code.DefineLabel();
            var subroutine = code.DefineLabel();
            var outerHandler = code.DefineLabel();
            var end = code.DefineLabel();

            code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(normalEnd).Jsr(subroutine).Goto(end);
            code.MarkLabel(handler).Astore0().Jsr(subroutine).Aload0().Athrow();
            code.MarkLabel(subroutine).Astore1().GetStatic(Field("Subject", "total", "I")).Iconst1().Iadd().PutStatic(Field("Subject", "total", "I")).Ret(1);
            code.MarkLabel(outerHandler).Pop().Bipush(7).InvokeStatic(Method("Lib", "say", "(I)V"));
            code.MarkLabel(end).Return();
            tables.Catch(start, normalEnd, handler);
            tables.Catch(start, outerHandler, outerHandler, "Failure");
        });

        method.Cil.Should().Equal(
            "try",
            "try",
            "call Lib.fail",
            "leave L0",
            "fault",
            "ldsfld Subject.total",
            "ldc.i4 1",
            "add",
            "stsfld Subject.total",
            "endfinally",
            "end",
            "L0:",
            "ldsfld Subject.total",
            "ldc.i4 1",
            "add",
            "stsfld Subject.total",
            "leave L1",
            "catch Failure",
            "pop",
            "leave L2",
            "end",
            "L2:",
            "ldc.i4 7",
            "call Lib.say",
            "L1:",
            "leave L3",
            "L3:",
            "ret");
        Subject.total = 0;
        method.CreateDelegate<Action>()();
        Subject.total.Should().Be(1);
        Lib.Said.Should().Equal("7");
    }

    /// <summary>
    /// The finally block returns itself, so the call is only a branch.
    /// </summary>
    [TestMethod]
    public void SubroutineWithoutReturn()
    {
        Compile(AccessFlag.Public, "m", "(I)I", (code, _) =>
        {
            var end = code.DefineLabel();
            var sub = code.DefineLabel();

            code.Iload1().Ifeq(end);
            code.Jsr(sub);
            code.MarkLabel(end);
            code.Iconst0().Ireturn();
            code.MarkLabel(sub);
            code.Pop();
            code.Iconst1().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 1",
            "brfalse L0",
            "br L1",
            "L0:",
            "ldc.i4 0",
            "ret",
            "L1:",
            "ldc.i4 1",
            "ret");
    }

    /// <summary>
    /// The inner subroutine returns to the caller of the outer one. So the outer one never gets to the call of itself.
    /// </summary>
    [TestMethod]
    public void UnreachableRecursion()
    {
        var method = Compile("(I)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Jsr(a);
            code.Iconst1().Ireturn();
            code.MarkLabel(a);
            code.Astore1();
            code.Jsr(b);
            code.Jsr(a);
            code.MarkLabel(b);
            code.Pop();
            code.Ret(1);
        }).CreateDelegate<Func<int, int>>();
        method(0).Should().Be(1);
    }

    /// <summary>
    /// The same in a loop, whose types are only known after a second pass.
    /// </summary>
    [TestMethod]
    public void ReturnFromTwoSubroutinesInLoop()
    {
        var method = Compile("(I)I", code =>
        {
            var loop = code.DefineLabel();
            var b = code.DefineLabel();
            var a = code.DefineLabel();

            code.Jsr(a);
            code.Iload0().Ireturn();
            code.MarkLabel(loop);
            code.Jsr(b);
            code.Goto(loop);
            code.MarkLabel(b);
            code.Ret(2);
            code.MarkLabel(a);
            code.Astore2();
            code.Goto(loop);
        }).CreateDelegate<Func<int, int>>();
        method(4).Should().Be(4);
    }

    /// <summary>
    /// Two such pairs in each other.
    /// </summary>
    [TestMethod]
    public void ReturnFromTwoSubroutinesTwice()
    {
        var method = Compile("(I)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.Jsr(a);
            code.Iload0().Ireturn();
            code.MarkLabel(a);
            code.Astore1();
            code.Jsr(c);
            code.Jsr(b);
            code.AconstNull().Athrow();
            code.MarkLabel(b);
            code.Pop();
            code.Iinc(0, 1);
            code.Ret(1);
            code.MarkLabel(c);
            code.Astore2();
            code.Jsr(d);
            code.AconstNull().Athrow();
            code.MarkLabel(d);
            code.Pop();
            code.Iinc(0, 10);
            code.Ret(2);
        }).CreateDelegate<Func<int, int>>();
        method(4).Should().Be(15);
    }

    /// <summary>
    /// The inner subroutine returns to the caller of the outer one.
    /// </summary>
    [TestMethod]
    public void ReturnFromTwoSubroutines()
    {
        var method = Compile("(I)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Jsr(a);
            code.Iload0().Ireturn();
            code.MarkLabel(a);
            code.Astore1();
            code.Jsr(b);
            code.AconstNull().Athrow();
            code.MarkLabel(b);
            code.Pop();
            code.Iinc(0, 1);
            code.Ret(1);
        }).CreateDelegate<Func<int, int>>();
        method(4).Should().Be(5);
    }

    /// <summary>
    /// The last instruction of the subroutine falls through to code that can also be reached without it.
    /// </summary>
    [TestMethod]
    public void SubroutineFallsThroughToOtherCode()
    {
        var method = Compile("(I)I", code =>
        {
            var s = code.DefineLabel();
            var back = code.DefineLabel();
            var test = code.DefineLabel();
            var end = code.DefineLabel();

            code.Jsr(s);
            code.Goto(end);
            code.MarkLabel(s);
            code.Astore1();
            code.Goto(test);
            code.MarkLabel(back);
            code.Iinc(0, 7);
            code.Ret(1);
            code.MarkLabel(test);
            code.Iload0().Ifne(back);
            code.MarkLabel(end);
            code.Iload0().Ireturn();
        }).CreateDelegate<Func<int, int>>();
        method(0).Should().Be(0);
        method(3).Should().Be(10);
    }

    /// <summary>
    /// The targets of the switch are those of the same copy.
    /// </summary>
    [TestMethod]
    public void SwitchInSubroutine()
    {
        var method = Compile("(I)I", code =>
        {
            var s = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Jsr(s);
            code.Jsr(s);
            code.Iload0().Ireturn();
            code.MarkLabel(s);
            code.Astore1();
            code.Iload0().LookupSwitch(c, [(1, a), (100, b)]);
            code.MarkLabel(a);
            code.Iinc(0, 10);
            code.Goto(c);
            code.MarkLabel(b);
            code.Iinc(0, 20);
            code.MarkLabel(c);
            code.Iinc(0, 1);
            code.Ret(1);
        }).CreateDelegate<Func<int, int>>();
        method(1).Should().Be(13);
        method(100).Should().Be(122);
        method(5).Should().Be(7);
    }

    /// <summary>
    /// Code after a branch in the subroutine is also used without it.
    /// </summary>
    [TestMethod]
    public void CodeSharedWithSubroutine()
    {
        var method = Compile("(I)I", code =>
        {
            var s = code.DefineLabel();
            var o = code.DefineLabel();
            var r = code.DefineLabel();

            code.Iload0().Bipush(50).IfIcmpgt(o);
            code.Jsr(s);
            code.Iload0().Ireturn();
            code.MarkLabel(s);
            code.Astore1();
            code.Iload0().Ifgt(r);
            code.MarkLabel(o);
            code.Bipush(99).Ireturn();
            code.MarkLabel(r);
            code.Ret(1);
        }).CreateDelegate<Func<int, int>>();
        method(60).Should().Be(99);
        method(5).Should().Be(5);
        method(-5).Should().Be(99);
    }

    /// <summary>
    /// jsr_w has a longer distance.
    /// </summary>
    [TestMethod]
    public void WideCall()
    {
        var method = Compile("(I)I", code =>
        {
            var s = code.DefineLabel();

            code.JsrW(s);
            code.Iload0().Ireturn();
            code.MarkLabel(s);
            code.Astore1();
            code.Iinc(0, 3);
            code.Ret(1);
        }).CreateDelegate<Func<int, int>>();
        method(5).Should().Be(8);
    }

    /// <summary>
    /// Two calls one after the other.
    /// </summary>
    [TestMethod]
    public void SubroutineCalledTwice()
    {
        var method = Compile("(I)V", code =>
        {
            var close = code.DefineLabel();

            code.Jsr(close);
            code.Iinc(0, 1);
            code.Jsr(close);
            code.Return();
            code.MarkLabel(close);
            code.Astore1();
            code.Iload0().InvokeStatic(Method("Lib", "say", "(I)V"));
            code.Ret(1);
        }).CreateDelegate<Action<int>>();
        method(4);
        Lib.Said.Should().Equal("4", "5");
        Lib.Said.Clear();
    }

    /// <summary>
    /// A value is on the operand stack during both calls.
    /// </summary>
    [TestMethod]
    public void SubroutineCalledWithValueOnStack()
    {
        var method = Compile("(I)I", code =>
        {
            var s = code.DefineLabel();

            code.Iload0().Jsr(s);
            code.Iconst2().Imul().Jsr(s);
            code.Ireturn();
            code.MarkLabel(s);
            code.Astore1();
            code.Ldc(String("s")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.Ret(1);
        }).CreateDelegate<Func<int, int>>();
        method(21).Should().Be(42);
        Lib.Said.Should().Equal("s", "s");
        Lib.Said.Clear();
    }

    /// <summary>
    /// The subroutine has two ret instructions.
    /// </summary>
    [TestMethod]
    public void SubroutineWithTwoReturns()
    {
        var method = Compile("(Ljava/lang/Object;)I", code =>
        {
            var s = code.DefineLabel();
            var x = code.DefineLabel();

            code.Iconst1().Istore1();
            code.Jsr(s);
            code.Iload1().Ireturn();
            code.MarkLabel(s);
            code.Astore2();
            code.Aload0().IfNonNull(x);
            code.Ret(2);
            code.MarkLabel(x);
            code.Iinc(1, 1);
            code.Ret(2);
        }).CreateDelegate<Func<object, int>>();
        method("x").Should().Be(2);
        method(null!).Should().Be(1);
    }

    /// <summary>
    /// The code of a subroutine continues with that of another one.
    /// </summary>
    [TestMethod]
    public void SubroutineFallsThroughToAnotherOne()
    {
        Compile("(I)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Jsr(a);
            code.Fload0().Freturn();
            code.MarkLabel(a);
            code.Pop();
            code.Jsr(b);
            code.Iload0().Ireturn();
            code.MarkLabel(b);
            code.Astore1();
            code.Iinc(0, 1);
            code.Ret(1);
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "starg 0",
            "ldarg 0",
            "ret");
    }

    /// <summary>
    /// After the call of a subroutine that never returns there is another one. The first one calls a subroutine that does return.
    /// </summary>
    [TestMethod]
    public void SubroutineAfterCallWithoutReturn()
    {
        Compile("(I)I", code =>
        {
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var a = code.DefineLabel();
            var d = code.DefineLabel();

            code.Iload0().Ifeq(c);
            code.Jsr(a);
            code.MarkLabel(b);
            code.Astore1();
            code.Iinc(0, 1);
            code.Ret(1);
            code.MarkLabel(c);
            code.Jsr(b);
            code.Jsr(b);
            code.Iload0().Ireturn();
            code.MarkLabel(a);
            code.Pop();
            code.Jsr(d);
            code.AconstNull().Athrow();
            code.MarkLabel(d);
            code.Astore1();
            code.Iinc(0, 2);
            code.Ret(1);
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "br L1",
            "L0:",
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "starg 0",
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "starg 0",
            "ldarg 0",
            "ret",
            "L1:",
            "ldarg 0",
            "ldc.i4 2",
            "add",
            "starg 0",
            "ldnull",
            "call UnmapException",
            "throw");
    }

    /// <summary>
    /// Only one instruction of the subroutine is protected.
    /// </summary>
    [TestMethod]
    public void ProtectedInstructionInSubroutine()
    {
        Compile("(I)I", (code, method) =>
        {
            var s = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Jsr(s);
            code.Iload0().Ireturn();
            code.MarkLabel(s);
            code.Astore1();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Ret(1);
            code.MarkLabel(h);
            code.Pop();
            code.Iinc(0, 1);
            code.Ret(1);
            method.Catch(a, b, h, "java/lang/Exception");
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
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
            "br L3",
            "L2:",
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "starg 0",
            "L3:",
            "ldarg 0",
            "ret");
    }

    /// <summary>
    /// Only the last case of a switch leads to ret.
    /// </summary>
    [TestMethod]
    public void SwitchInSubroutineWithOneReturn()
    {
        Compile("(I)I", code =>
        {
            var s = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Jsr(s);
            code.Iload0().Ireturn();
            code.MarkLabel(s);
            code.Astore1();
            code.Iload0().TableSwitch(c, 5, [a, b]);
            code.MarkLabel(a);
            code.Ret(1);
            code.MarkLabel(b);
            code.Iinc(0, 1);
            code.Ret(1);
            code.MarkLabel(c);
            code.Iinc(0, 2);
            code.Ret(1);
        }).Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "ldloc 0",
            "ldc.i4 5",
            "beq L0",
            "ldloc 0",
            "ldc.i4 6",
            "beq L1",
            "br L2",
            "L0:",
            "br L3",
            "L1:",
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "starg 0",
            "br L3",
            "L2:",
            "ldarg 0",
            "ldc.i4 2",
            "add",
            "starg 0",
            "L3:",
            "ldarg 0",
            "ret");
    }

    /// <summary>
    /// The inner subroutine branches into the outer one.
    /// </summary>
    [TestMethod]
    public void BranchIntoOuterSubroutine()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, _) =>
        {
            var outer = code.DefineLabel();
            var outBlock = code.DefineLabel();
            var inner = code.DefineLabel();

            code.Jsr(outer);
            code.Return();
            code.MarkLabel(outer);
            code.Astore2();
            code.Jsr(inner);
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.MarkLabel(outBlock);
            code.Iinc(1, 1);
            code.Ret(2);
            code.MarkLabel(inner);
            code.Astore3();
            code.Iload1().Ifeq(outBlock);
            code.Ret(3);
        }).Cil.Should().Equal(
            "ldarg 1",
            "brfalse L0",
            "ldarg 0",
            "callvirt Subject.close",
            "L0:",
            "ldarg 1",
            "ldc.i4 1",
            "add",
            "starg 1",
            "ret");
    }

    /// <summary>
    /// The code can end with a call if the subroutine never returns.
    /// </summary>
    [TestMethod]
    public void CallWithoutReturnAtEndOfCode()
    {
        Compile("()V", code =>
        {
            var s = code.DefineLabel();
            var c = code.DefineLabel();

            code.Goto(c);
            code.MarkLabel(s);
            code.Pop();
            code.Return();
            code.MarkLabel(c);
            code.Jsr(s);
        }).Cil.Should().Equal(
            "br L0",
            "L1:",
            "ret",
            "L0:",
            "br L1");
    }

    /// <summary>
    /// The subroutine is called from two blocks that stand in reverse order, and consists of such blocks itself.
    /// </summary>
    [TestMethod]
    public void SubroutineBetweenBlocksInReverseOrder()
    {
        var method = Compile("(I)I", code =>
        {
            var first = code.DefineLabel();
            var second = code.DefineLabel();
            var third = code.DefineLabel();
            var subroutine = code.DefineLabel();
            var subroutineReturn = code.DefineLabel();
            var subroutineEnd = code.DefineLabel();

            code.Goto(first);
            code.MarkLabel(third).Iload0().Ireturn();
            code.MarkLabel(second).Jsr(subroutine).Goto(third);
            code.MarkLabel(first).Jsr(subroutine).Goto(second);
            code.MarkLabel(subroutine).Astore1().Iinc(0, 10).Goto(subroutineEnd);
            code.MarkLabel(subroutineReturn).Ret(1);
            code.MarkLabel(subroutineEnd).Iinc(0, 1).Goto(subroutineReturn);
        }).CreateDelegate<Func<int, int>>();

        method(5).Should().Be(27);
    }

    /// <summary>
    /// Every subroutine calls the next one. The order in which they stand in the code makes no difference.
    /// </summary>
    /// <param name="step">
    /// How far apart the numbers of two neighbouring subroutines are. It has no common divisor with their number, so each of them comes once.
    /// </param>
    [TestMethod]
    [Timeout(20000)]
    [DataRow(1, DisplayName = "in order")]
    [DataRow(1599, DisplayName = "in reverse order")]
    [DataRow(1001, DisplayName = "in no order")]
    public void LongChainOfSubroutines(int step)
    {
        const int SubroutineCount = 1600;

        Compile("()V", code =>
        {
            var subroutines = Enumerable.Range(0, SubroutineCount).Select(_ => code.DefineLabel()).ToArray();

            code.Jsr(subroutines[0]).Return();
            for (var position = 0; position < SubroutineCount; position++)
            {
                var i = position * step % SubroutineCount;
                code.MarkLabel(subroutines[i]).Astore((ushort)i);
                if (i + 1 < SubroutineCount)
                    code.Jsr(subroutines[i + 1]);

                code.Ret((ushort)i);
            }
        }, maxLocals: SubroutineCount).Error.Should().BeNull();
    }

    /// <summary>
    /// A class file of Java 6 can have stack map frames, but these can't describe a subroutine. If they don't fit, the types are inferred.
    /// </summary>
    [TestMethod]
    public void SubroutineInJava6()
    {
        Version = ClassFormatVersion.Java6;
        Compile("(I)I", (code, tables) =>
        {
            var subroutine = code.DefineLabel();

            code.Jsr(subroutine).Iload0().Ireturn();
            tables.Frame(["java/lang/String"]);
            code.MarkLabel(subroutine).Astore1().Iinc(0, 1).Ret(1);
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "starg 0",
            "ldarg 0",
            "ret");
    }

    /// <summary>
    /// Every subroutine calls the next one twice, so there would be 2 to the power of 30 copies of the last one.
    /// </summary>
    [TestMethod]
    public void TooManyCopiesOfSubroutine()
    {
        const int SubroutineCount = 30;

        var method = Compile("()V", code =>
        {
            var subroutines = Enumerable.Range(0, SubroutineCount).Select(_ => code.DefineLabel()).ToArray();

            code.Jsr(subroutines[0]).Return();
            for (var i = 0; i < SubroutineCount; i++)
            {
                code.MarkLabel(subroutines[i]).Astore((ushort)i);
                if (i + 1 < SubroutineCount)
                    code.Jsr(subroutines[i + 1]).Jsr(subroutines[i + 1]);

                code.Ret((ushort)i);
            }
        }, maxLocals: SubroutineCount);
        method.Error!.Message.Should().StartWith("Too many calls of subroutines inside each other");
    }

}
