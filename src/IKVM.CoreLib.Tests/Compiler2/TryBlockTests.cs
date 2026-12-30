using System;
using System.Linq;

using FluentAssertions;

using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// How the entries of the exception table become try blocks. .NET can only enter a block at its beginning, and blocks have to be nested.
/// </summary>
[TestClass]
public class TryBlockTests : CompilerTestBase
{

    /// <summary>
    /// The handler for finally protects the try block and the catch handler, but not the copies of itself.
    /// </summary>
    [TestMethod]
    public void TryCatchFinally()
    {
        Compile("(I)I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var h = code.DefineLabel();
            var i = code.DefineLabel();

            code.MarkLabel(a);
            code.Iload0().InvokeStatic(Method("Lib", "get", "(I)I")).Istore1();
            code.MarkLabel(b);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Iload1().Ireturn();
            code.MarkLabel(c);
            code.Astore1();
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(d);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.IconstM1().Ireturn();
            code.MarkLabel(h);
            code.Astore2();
            code.MarkLabel(i);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload2().Athrow();
            method.Catch(a, b, c, "java/lang/RuntimeException");
            method.Catch(a, b, h);
            method.Catch(c, d, h);
            method.Catch(h, i, h);
        }).Cil.Should().Equal(
            "try",
            "try",
            "ldarg 0",
            "call Lib.get",
            "stloc 0",
            "leave L0",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaRuntimeException>",
            "dup",
            "brtrue L1",
            "rethrow",
            "L1:",
            "pop",
            "leave L2",
            "end",
            "fault",
            "call Lib.close",
            "endfinally",
            "end",
            "L0:",
            "call Lib.close",
            "ldloc 0",
            "ret",
            "L2:",
            "try",
            "call Lib.work",
            "leave L3",
            "fault",
            "call Lib.close",
            "endfinally",
            "end",
            "L3:",
            "call Lib.close",
            "ldc.i4 -1",
            "ret");
    }

    /// <summary>
    /// A return in a try block with finally, and all of it in one with catch. javac writes two entries for the outer block, which are one
    /// block again.
    /// </summary>
    [TestMethod]
    public void OuterBlockWithTwoRanges()
    {
        Compile("(I)I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var h = code.DefineLabel();
            var i = code.DefineLabel();

            code.MarkLabel(a);
            code.Iload0().InvokeStatic(Method("Lib", "get", "(I)I")).Istore1();
            code.MarkLabel(b);
            code.Iconst1().PutStatic(Field("Subject", "total", "I"));
            code.Iload1();
            code.MarkLabel(c);
            code.Ireturn();
            code.MarkLabel(h);
            code.Astore2();
            code.Iconst1().PutStatic(Field("Subject", "total", "I"));
            code.Aload2().Athrow();
            code.MarkLabel(i);
            code.Pop();
            code.IconstM1().Ireturn();
            method.Catch(a, b, h);
            method.Catch(a, c, i, "java/lang/RuntimeException");
            method.Catch(h, i, i, "java/lang/RuntimeException");
        }).Cil.Should().Equal(
            "try",
            "try",
            "ldarg 0",
            "call Lib.get",
            "stloc 0",
            "leave L0",
            "fault",
            "ldc.i4 1",
            "stsfld Subject.total",
            "endfinally",
            "end",
            "L0:",
            "ldc.i4 1",
            "stsfld Subject.total",
            "ldloc 0",
            "stloc 1",
            "leave L1",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaRuntimeException>",
            "dup",
            "brtrue L2",
            "rethrow",
            "L2:",
            "pop",
            "leave L3",
            "end",
            "L3:",
            "ldc.i4 -1",
            "ret",
            "L1:",
            "ldloc 1",
            "ret");
    }

    /// <summary>
    /// The outer block has different handlers for its two parts. So the inner handler can't be in the outer block, and stays a catch
    /// handler.
    /// </summary>
    [TestMethod]
    public void OuterHandlerForOtherException()
    {
        Compile("(I)I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var h = code.DefineLabel();
            var i = code.DefineLabel();

            code.MarkLabel(a);
            code.Iload0().InvokeStatic(Method("Lib", "get", "(I)I")).Istore1();
            code.MarkLabel(b);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Iload1();
            code.MarkLabel(c);
            code.Ireturn();
            code.MarkLabel(h);
            code.Astore2();
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload2().Athrow();
            code.MarkLabel(i);
            code.Pop();
            code.IconstM1().Ireturn();
            method.Catch(a, b, h);
            method.Catch(a, c, i, "java/lang/RuntimeException");
            method.Catch(h, i, i, "java/lang/Exception");
        }).Cil.Should().Equal(
            "try",
            "try",
            "ldarg 0",
            "call Lib.get",
            "stloc 0",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 1",
            "leave L1",
            "end",
            "L0:",
            "call Lib.close",
            "ldloc 0",
            "stloc 2",
            "leave L2",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaRuntimeException>",
            "dup",
            "brtrue L3",
            "rethrow",
            "L3:",
            "pop",
            "leave L4",
            "end",
            "L2:",
            "ldloc 2",
            "ret",
            "L1:",
            "try",
            "ldloc 1",
            "stloc 3",
            "call Lib.close",
            "ldloc 3",
            "call UnmapException",
            "throw",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L5",
            "rethrow",
            "L5:",
            "pop",
            "leave L4",
            "end",
            "L4:",
            "ldc.i4 -1",
            "ret");
    }

    /// <summary>
    /// The second range is divided where the first one ends.
    /// </summary>
    [TestMethod]
    public void OverlappingRanges()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var h = code.DefineLabel();
            var i = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(b);
            code.InvokeStatic(Method("Lib", "two", "()V"));
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "three", "()V"));
            code.MarkLabel(d);
            code.Return();
            code.MarkLabel(h);
            code.Pop();
            code.Return();
            code.MarkLabel(i);
            code.Pop();
            code.Return();
            method.Catch(a, c, h, "java/lang/Exception");
            method.Catch(b, d, i, "java/lang/RuntimeException");
        }).Cil.Should().Equal(
            "try",
            "call Lib.one",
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
            "try",
            "try",
            "call Lib.two",
            "leave L3",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L4",
            "rethrow",
            "L4:",
            "pop",
            "leave L2",
            "end",
            "L3:",
            "call Lib.three",
            "leave L5",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaRuntimeException>",
            "dup",
            "brtrue L6",
            "rethrow",
            "L6:",
            "pop",
            "leave L7",
            "end",
            "L5:",
            "ret",
            "L2:",
            "ret",
            "L7:",
            "ret");
    }

    /// <summary>
    /// The range is divided at the target of the branch.
    /// </summary>
    [TestMethod]
    public void BranchIntoRange()
    {
        Compile("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var h = code.DefineLabel();

            code.Iload0().Ifeq(b);
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(b);
            code.InvokeStatic(Method("Lib", "two", "()V"));
            code.MarkLabel(c);
            code.Return();
            code.MarkLabel(h);
            code.Pop();
            code.Return();
            method.Catch(a, c, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "try",
            "call Lib.one",
            "leave L0",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L1",
            "end",
            "L0:",
            "try",
            "call Lib.two",
            "leave L2",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L1",
            "end",
            "L2:",
            "ret",
            "L1:",
            "ret");
    }

    /// <summary>
    /// A subroutine returns into the middle of a protected range.
    /// </summary>
    [TestMethod]
    public void SubroutineReturnsIntoRange()
    {
        Compile("()V", (code, method) =>
        {
            var back = code.DefineLabel();
            var s = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var x = code.DefineLabel();

            code.Jsr(s);
            code.MarkLabel(back);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Return();
            code.MarkLabel(s);
            code.Astore1();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Ret(1);
            code.MarkLabel(h);
            code.Pop();
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Goto(b);
            code.MarkLabel(x);
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
            method.Catch(back, s, x);
            method.Catch(h, x, x);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L1",
            "end",
            "L0:",
            "br L2",
            "L1:",
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L3",
            "end",
            "L2:",
            "try",
            "call Lib.work",
            "leave L4",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L3",
            "end",
            "L3:",
            "ret",
            "L4:",
            "ret");
    }

    /// <summary>
    /// Two entries with the same handler, and one with another handler between them. The first entry that protects an instruction counts, so the order
    /// matters.
    /// </summary>
    [TestMethod]
    public void OrderOfEntries()
    {
        Compile("(I)V", (code, tables) =>
        {
            var firstStart = code.DefineLabel();
            var firstEnd = code.DefineLabel();
            var secondStart = code.DefineLabel();
            var secondEnd = code.DefineLabel();
            var handler = code.DefineLabel();
            var otherHandler = code.DefineLabel();

            code.Iload0().Ifeq(secondStart);
            code.MarkLabel(firstStart).InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(firstEnd).Return();
            code.MarkLabel(secondStart).InvokeStatic(Method("Lib", "two", "()V"));
            code.MarkLabel(secondEnd).Return();
            code.MarkLabel(handler).Pop().Return();
            code.MarkLabel(otherHandler).Pop().Return();
            tables.Catch(firstStart, firstEnd, handler, "java/lang/RuntimeException");
            tables.Catch(secondStart, secondEnd, otherHandler);
            tables.Catch(secondStart, secondEnd, handler, "java/lang/RuntimeException");
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "try",
            "call Lib.one",
            "leave L1",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaRuntimeException>",
            "dup",
            "brtrue L2",
            "rethrow",
            "L2:",
            "pop",
            "leave L3",
            "end",
            "L1:",
            "ret",
            "L0:",
            "try",
            "try",
            "call Lib.two",
            "leave L4",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L5",
            "end",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaRuntimeException>",
            "dup",
            "brtrue L6",
            "rethrow",
            "L6:",
            "pop",
            "leave L3",
            "end",
            "L4:",
            "ret",
            "L3:",
            "ret",
            "L5:",
            "ret");
    }

    /// <summary>
    /// javac divides a range at every return. The parts are one block again if nothing between them can throw or be seen by the handler: a load and a
    /// return can stand there, but not a call.
    /// </summary>
    [TestMethod]
    public void RangeDividedByReturns()
    {
        Compile("(I)I", (code, tables) =>
        {
            var firstStart = code.DefineLabel();
            var firstEnd = code.DefineLabel();
            var secondStart = code.DefineLabel();
            var secondEnd = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(firstStart).Iload0().InvokeStatic(Method("Lib", "get", "(I)I")).Ifeq(secondStart);
            code.Iload0();
            code.MarkLabel(firstEnd).Ireturn();
            code.MarkLabel(secondStart).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(secondEnd).Iload0().Ireturn();
            code.MarkLabel(handler).Pop().IconstM1().Ireturn();
            tables.Catch(firstStart, firstEnd, handler, "java/lang/RuntimeException");
            tables.Catch(secondStart, secondEnd, handler, "java/lang/RuntimeException");
        }).Cil.Should().Equal(
            "try",
            "ldarg 0",
            "call Lib.get",
            "brfalse L0",
            "ldarg 0",
            "stloc 0",
            "leave L1",
            "L0:",
            "call Lib.work",
            "leave L2",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaRuntimeException>",
            "dup",
            "brtrue L3",
            "rethrow",
            "L3:",
            "pop",
            "leave L4",
            "end",
            "L2:",
            "ldarg 0",
            "ret",
            "L4:",
            "ldc.i4 -1",
            "ret",
            "L1:",
            "ldloc 0",
            "ret");
        Compile("(I)I", (code, tables) =>
        {
            var firstStart = code.DefineLabel();
            var firstEnd = code.DefineLabel();
            var secondStart = code.DefineLabel();
            var secondEnd = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(firstStart).InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(firstEnd).InvokeStatic(Method("Lib", "two", "()V"));
            code.MarkLabel(secondStart).InvokeStatic(Method("Lib", "three", "()V"));
            code.MarkLabel(secondEnd).Iload0().Ireturn();
            code.MarkLabel(handler).Pop().IconstM1().Ireturn();
            tables.Catch(firstStart, firstEnd, handler, "java/lang/RuntimeException");
            tables.Catch(secondStart, secondEnd, handler, "java/lang/RuntimeException");
        }).Cil.Should().Equal(
            "try",
            "call Lib.one",
            "leave L0",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaRuntimeException>",
            "dup",
            "brtrue L1",
            "rethrow",
            "L1:",
            "pop",
            "leave L2",
            "end",
            "L0:",
            "call Lib.two",
            "try",
            "call Lib.three",
            "leave L3",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaRuntimeException>",
            "dup",
            "brtrue L4",
            "rethrow",
            "L4:",
            "pop",
            "leave L2",
            "end",
            "L3:",
            "ldarg 0",
            "ret",
            "L2:",
            "ldc.i4 -1",
            "ret");
    }

    /// <summary>
    /// A branch from outside divides the block. Then a branch between its parts comes from outside as well and divides it again, and so on. The compiler
    /// doesn't look for all of them one after the other, but divides the block at all targets.
    /// </summary>
    [TestMethod]
    public void BlockIsDividedAgainAndAgain()
    {
        const int PartCount = 20;

        var method = Compile("(I)I", (code, tables) =>
        {
            var parts = Enumerable.Range(0, PartCount).Select(_ => code.DefineLabel()).ToArray();
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            code.Iload0().Ifeq(parts[0]);
            code.MarkLabel(start);
            for (var i = 0; i < PartCount; i++)
            {
                // this branch leads over the beginning of the next part into the one after it
                if (i + 1 < PartCount)
                    code.InvokeStatic(Method("Lib", "isOpen", "()Z")).Ifne(parts[i + 1]);

                code.MarkLabel(parts[i]).Iinc(0, 1);
            }

            code.Iload0().Bipush(100).IfIcmplt(end);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(end).Iload0().Ireturn();
            code.MarkLabel(handler).Pop().IconstM1().Ireturn();
            tables.Catch(start, end, handler);
        });

        method.Error.Should().BeNull();
        method.Cil.Count(i => i == "try").Should().BeGreaterThan(PartCount - 2);
        method.CreateDelegate<Func<int, int>>()(0).Should().Be(PartCount / 2 + 1);
        method.CreateDelegate<Func<int, int>>()(1000).Should().Be(-1);
    }

    /// <summary>
    /// Compiles a method whose exception table is a stair: each entry begins one instruction after the one before it, and all end at the same place.
    /// The first one has to be the innermost block everywhere.
    /// </summary>
    /// <param name="count">The number of entries.</param>
    /// <param name="handlerCount">The number of handlers that they have.</param>
    /// <returns></returns>
    CompiledMethod CompileStairs(int count, int handlerCount) => Compile("()I", (code, tables) =>
    {
        var starts = Enumerable.Range(0, count).Select(_ => code.DefineLabel()).ToArray();
        var handlers = Enumerable.Range(0, handlerCount).Select(_ => code.DefineLabel()).ToArray();
        var end = code.DefineLabel();

        foreach (var start in starts)
            code.MarkLabel(start).Nop();

        code.InvokeStatic(Method("Lib", "failOtherwise", "()V"));
        code.MarkLabel(end).IconstM1().Ireturn();
        for (var i = 0; i < handlerCount; i++)
            code.MarkLabel(handlers[i]).Pop().Sipush((short)i).Ireturn();

        for (var i = 0; i < count; i++)
            tables.Catch(starts[i], end, handlers[i % handlerCount], "java/lang/RuntimeException");
    });

    /// <summary>
    /// The JVM takes the first entry that fits, so another one with the same handler means nothing where they overlap. There is a single block for all of
    /// them.
    /// </summary>
    [TestMethod]
    public void OverlappingRangesWithSameHandler()
    {
        var method = CompileStairs(count: 1000, handlerCount: 1);

        method.Cil.Count(i => i == "try").Should().Be(1);
        method.CreateDelegate<Func<int>>()().Should().Be(0);
    }

    /// <summary>
    /// With different handlers every entry needs a block of its own at every place where another one begins.
    /// </summary>
    [TestMethod]
    public void OverlappingRangesWithDifferentHandlers()
    {
        var method = CompileStairs(count: 20, handlerCount: 20);

        method.Cil.Count(i => i == "try").Should().Be(20 * 21 / 2);
        method.CreateDelegate<Func<int>>()().Should().Be(0);
    }

    /// <summary>
    /// If there would be too many blocks, the method throws an error when it is called.
    /// </summary>
    [TestMethod]
    public void TooManyOverlappingRanges()
    {
        var method = CompileStairs(count: 300, handlerCount: 300);

        method.Error.Should().BeOfType<VerifyException>().Which.Message.Should().StartWith("Too many overlapping entries in the exception table");
        method.Invoking(m => m.CreateDelegate<Func<int>>()()).Should().Throw<JavaError>().WithMessage("java.lang.VerifyError: Too many overlapping entries*");
    }

}
