using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Synchronized methods and blocks. If all exits of a try block release the lock, a finally handler does it, and the exits don't do it
/// themselves. Otherwise a thread that is aborted could keep the lock, or release it twice.
/// </summary>
[TestClass]
public class SynchronizedTests : CompilerTestBase
{

    /// <summary>
    /// Both exits release the lock.
    /// </summary>
    [TestMethod]
    public void TwoExits()
    {
        Compile("(Ljava/lang/Object;I)I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var more = code.DefineLabel();
            var c = code.DefineLabel();
            var h = code.DefineLabel();
            var i = code.DefineLabel();

            code.Aload0().Dup().Astore2();
            code.MonitorEnter();
            code.MarkLabel(a);
            code.Iload1().Ifne(more);
            code.Iconst1().Aload2().MonitorExit();
            code.MarkLabel(b);
            code.Ireturn();
            code.MarkLabel(more);
            code.InvokeStatic(Method("Lib", "next", "()I")).Aload2().MonitorExit();
            code.MarkLabel(c);
            code.Ireturn();
            code.MarkLabel(h);
            code.Astore3();
            code.Aload2().MonitorExit();
            code.MarkLabel(i);
            code.Aload3().Athrow();
            method.Catch(a, b, h);
            method.Catch(more, c, h);
            method.Catch(h, i, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "stloc 0",
            "call MonitorEnter",
            "try",
            "ldarg 1",
            "brtrue L0",
            "ldc.i4 1",
            "stloc 1",
            "leave L1",
            "L0:",
            "call Lib.next",
            "stloc 1",
            "leave L1",
            "finally",
            "ldloc 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L1:",
            "ldloc 1",
            "ret");
    }

    /// <summary>
    /// The result is stored until the lock has been released.
    /// </summary>
    [TestMethod]
    public void SynchronizedBlock()
    {
        Compile(AccessFlag.Public, "m", "(Ljava/lang/Object;)I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.Aload1().Dup().Astore2();
            code.MonitorEnter();
            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Aload2().MonitorExit();
            code.MarkLabel(b);
            code.Ireturn();
            code.MarkLabel(c);
            code.Astore3();
            code.Aload2().MonitorExit();
            code.MarkLabel(d);
            code.Aload3().Athrow();
            method.Catch(a, b, c);
            method.Catch(c, d, c);
        }).Cil.Should().Equal(
            "ldarg 1",
            "dup",
            "stloc 0",
            "call MonitorEnter",
            "try",
            "ldarg 0",
            "callvirt Subject.getCount",
            "stloc 1",
            "leave L0",
            "finally",
            "ldloc 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L0:",
            "ldloc 1",
            "ret");
    }

    /// <summary>
    /// The inner block is left into the outer one, from where the method returns.
    /// </summary>
    [TestMethod]
    public void NestedLocks()
    {
        Compile("(Ljava/lang/Object;Ljava/lang/Object;)I", (code, method) =>
        {
            var a = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var e = code.DefineLabel();
            var g = code.DefineLabel();
            var j = code.DefineLabel();

            code.Aload0().Dup().Astore2();
            code.MonitorEnter();
            code.MarkLabel(a);
            code.Aload1().Dup().Astore3();
            code.MonitorEnter();
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "next", "()I")).Aload3().MonitorExit();
            code.MarkLabel(d);
            code.Aload2().MonitorExit();
            code.MarkLabel(b);
            code.Ireturn();
            code.MarkLabel(h);
            code.Astore(4);
            code.Aload3().MonitorExit();
            code.MarkLabel(e);
            code.Aload(4).Athrow();
            code.MarkLabel(g);
            code.Astore(5);
            code.Aload2().MonitorExit();
            code.MarkLabel(j);
            code.Aload(5).Athrow();
            method.Catch(c, d, h);
            method.Catch(h, e, h);
            method.Catch(a, b, g);
            method.Catch(h, j, g);
        }).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "stloc 0",
            "call MonitorEnter",
            "try",
            "ldarg 1",
            "dup",
            "stloc 1",
            "call MonitorEnter",
            "try",
            "call Lib.next",
            "stloc 2",
            "leave L0",
            "finally",
            "ldloc 1",
            "call MonitorExit",
            "endfinally",
            "end",
            "L0:",
            "ldloc 2",
            "stloc 3",
            "leave L1",
            "finally",
            "ldloc 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L1:",
            "ldloc 3",
            "ret");
    }

    /// <summary>
    /// Eclipse leaves the exception on the operand stack while it releases the lock.
    /// </summary>
    [TestMethod]
    public void HandlerOfEclipse()
    {
        Compile("(Ljava/lang/Object;)I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var i = code.DefineLabel();

            code.Aload0().Dup().Astore1();
            code.MonitorEnter();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "next", "()I")).Aload1().MonitorExit();
            code.MarkLabel(b);
            code.Ireturn();
            code.MarkLabel(h);
            code.Aload1().MonitorExit();
            code.MarkLabel(i);
            code.Athrow();
            method.Catch(a, b, h);
            method.Catch(h, i, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "stloc 0",
            "call MonitorEnter",
            "try",
            "call Lib.next",
            "stloc 1",
            "leave L0",
            "finally",
            "ldloc 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L0:",
            "ldloc 1",
            "ret");
    }

    /// <summary>
    /// A local variable is loaded between the release of the lock and the return.
    /// </summary>
    [TestMethod]
    public void ResultIsLoadedAfterRelease()
    {
        Compile("(Ljava/lang/Object;)I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "next", "()I")).Istore1();
            code.Aload0().MonitorExit();
            code.Iload1().Ireturn();
            code.MarkLabel(b);
            code.Nop();
            code.Nop();
            code.MarkLabel(h);
            code.Astore2();
            code.Aload0().MonitorExit();
            code.Aload2().Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "try",
            "call Lib.next",
            "stloc 0",
            "ldloc 0",
            "stloc 1",
            "leave L0",
            "finally",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L0:",
            "ldloc 1",
            "ret");
    }

    /// <summary>
    /// One exit leaves the loop, the other one continues it.
    /// </summary>
    [TestMethod]
    public void LockInLoop()
    {
        Compile("(Ljava/lang/Object;I)V", (code, method) =>
        {
            var again = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var on = code.DefineLabel();
            var c = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(again);
            code.Aload0().Dup().Astore2();
            code.MonitorEnter();
            code.MarkLabel(a);
            code.Iinc(1, -1);
            code.Iload1().Ifgt(on);
            code.Aload2().MonitorExit();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(on);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Aload2().MonitorExit();
            code.MarkLabel(c);
            code.Goto(again);
            code.MarkLabel(h);
            code.Astore3();
            code.Aload2().MonitorExit();
            code.Aload3().Athrow();
            method.Catch(a, b, h);
            method.Catch(on, c, h);
        }).Cil.Should().Equal(
            "L0:",
            "ldarg 0",
            "dup",
            "stloc 0",
            "call MonitorEnter",
            "try",
            "ldarg 1",
            "ldc.i4 -1",
            "add",
            "starg 1",
            "ldarg 1",
            "ldc.i4 0",
            "bgt L1",
            "leave L2",
            "L1:",
            "call Lib.work",
            "leave L3",
            "finally",
            "ldloc 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L3:",
            "br L0",
            "L2:",
            "ret");
    }

    /// <summary>
    /// The block has an endless loop, so only the handler releases the lock.
    /// </summary>
    [TestMethod]
    public void BlockWithoutExit()
    {
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var h = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Goto(a);
            code.MarkLabel(h);
            code.Astore1();
            code.Aload0().MonitorExit();
            code.Aload1().Athrow();
            method.Catch(a, h, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "L0:",
            "try",
            "call Lib.work",
            "br L0",
            "finally",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "ldnull",
            "throw");
    }

    /// <summary>
    /// One of the exits keeps the lock. So a finally handler would release it where the Java code doesn't.
    /// </summary>
    [TestMethod]
    public void ExitWithoutRelease()
    {
        Compile("(Ljava/lang/Object;I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var outBlock = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.Iload1().Ifne(outBlock);
            code.Aload0().MonitorExit();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore2();
            code.Aload0().MonitorExit();
            code.Aload2().Athrow();
            code.MarkLabel(outBlock);
            code.Return();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "try",
            "ldarg 1",
            "brfalse L0",
            "leave L1",
            "L0:",
            "ldarg 0",
            "call MonitorExit",
            "leave L2",
            "fault",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L2:",
            "ret",
            "L1:",
            "ret");
    }

    /// <summary>
    /// A branch leads past the release of the lock.
    /// </summary>
    [TestMethod]
    public void BranchToExitAfterRelease()
    {
        Compile("(Ljava/lang/Object;I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var end = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.Iload1().Ifne(end);
            code.Aload0().MonitorExit();
            code.MarkLabel(end);
            code.Return();
            code.MarkLabel(b);
            code.Nop();
            code.MarkLabel(h);
            code.Astore2();
            code.Aload0().MonitorExit();
            code.Aload2().Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "try",
            "ldarg 1",
            "brtrue L0",
            "ldarg 0",
            "call MonitorExit",
            "L0:",
            "leave L1",
            "fault",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L1:",
            "ret");
    }

    /// <summary>
    /// The exit releases another object than the handler.
    /// </summary>
    [TestMethod]
    public void ExitReleasesOtherLock()
    {
        Compile("(Ljava/lang/Object;Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.Aload1().MonitorExit();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore2();
            code.Aload0().MonitorExit();
            code.Aload2().Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "try",
            "ldarg 1",
            "call MonitorExit",
            "leave L0",
            "fault",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The code stores another object in the local variable with the lock.
    /// </summary>
    [TestMethod]
    public void LocalVariableIsChanged()
    {
        Compile("(Ljava/lang/Object;Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.Aload1().Astore0();
            code.Aload0().MonitorExit();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore2();
            code.Aload0().MonitorExit();
            code.Aload2().Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "try",
            "ldarg 1",
            "starg 0",
            "ldarg 0",
            "call MonitorExit",
            "leave L0",
            "fault",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The protected range doesn't end with the release of the lock, so the handler would release it a second time if the call after it
    /// threw.
    /// </summary>
    [TestMethod]
    public void CallAfterRelease()
    {
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.Aload0().MonitorExit();
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Return();
            code.MarkLabel(b);
            code.Nop();
            code.MarkLabel(h);
            code.Astore2();
            code.Aload0().MonitorExit();
            code.Aload2().Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "try",
            "ldarg 0",
            "call MonitorExit",
            "call Lib.work",
            "leave L0",
            "fault",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// An exception handler outside of the block releases the lock as well.
    /// </summary>
    [TestMethod]
    public void ExitThroughHandler()
    {
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var h = code.DefineLabel();
            var k = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Aload0().MonitorExit();
            code.MarkLabel(c);
            code.Return();
            code.MarkLabel(h);
            code.Astore2();
            code.Aload0().MonitorExit();
            code.Aload2().Athrow();
            code.MarkLabel(k);
            code.Pop();
            code.Aload0().MonitorExit();
            code.Return();
            method.Catch(a, b, k, "java/lang/Exception");
            method.Catch(a, c, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "try",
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
            "ldarg 0",
            "call MonitorExit",
            "leave L3",
            "fault",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L3:",
            "ret",
            "L2:",
            "ldarg 0",
            "call MonitorExit",
            "leave L4",
            "L4:",
            "ret");
    }

    /// <summary>
    /// Every block is looked at by itself. One is left without a release of the lock, the other one is never left.
    /// </summary>
    [TestMethod]
    public void TwoBlocksWithSameHandler()
    {
        Compile("(Ljava/lang/Object;I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var x = code.DefineLabel();
            var h = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.Iload1().Ifne(x);
            code.Aload0().MonitorExit();
            code.MarkLabel(b);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Return();
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(x);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Goto(x);
            code.MarkLabel(h);
            code.Astore2();
            code.Aload0().MonitorExit();
            code.Aload2().Athrow();
            method.Catch(a, b, h);
            method.Catch(c, h, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "try",
            "ldarg 1",
            "brfalse L0",
            "leave L1",
            "L0:",
            "ldarg 0",
            "call MonitorExit",
            "leave L2",
            "fault",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L2:",
            "call Lib.work",
            "leave L3",
            "L3:",
            "ret",
            "L1:",
            "try",
            "call Lib.work",
            "br L1",
            "finally",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "ldnull",
            "throw");
    }

    /// <summary>
    /// The release of the lock is protected by another handler.
    /// </summary>
    [TestMethod]
    public void ReleaseInInnerTryBlock()
    {
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var k = code.DefineLabel();
            var d = code.DefineLabel();
            var h = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Aload0().MonitorExit();
            code.MarkLabel(c);
            code.Return();
            code.MarkLabel(k);
            code.Pop();
            code.Aload0().MonitorExit();
            code.MarkLabel(d);
            code.Return();
            code.MarkLabel(h);
            code.Astore2();
            code.Aload0().MonitorExit();
            code.Aload2().Athrow();
            method.Catch(b, c, k, "java/lang/Exception");
            method.Catch(a, d, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "try",
            "call Lib.work",
            "try",
            "ldarg 0",
            "call MonitorExit",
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
            "leave L3",
            "L2:",
            "ldarg 0",
            "call MonitorExit",
            "leave L4",
            "fault",
            "ldarg 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L4:",
            "ret",
            "L3:",
            "ret");
    }

    /// <summary>
    /// The handler does more than to release the lock, so it stays a fault handler.
    /// </summary>
    [TestMethod]
    public void HandlerWithOtherCall()
    {
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Aload0().MonitorEnter();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Aload0().MonitorExit();
            code.MarkLabel(b);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Return();
            code.MarkLabel(h);
            code.Astore1();
            code.Aload0().MonitorExit();
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Aload1().Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "try",
            "call Lib.work",
            "ldarg 0",
            "call MonitorExit",
            "leave L0",
            "fault",
            "ldarg 0",
            "call MonitorExit",
            "call Lib.work",
            "endfinally",
            "end",
            "L0:",
            "call Lib.work",
            "leave L1",
            "L1:",
            "ret");
    }

    /// <summary>
    /// The method locks its class. The lock is also released if an exception is thrown.
    /// </summary>
    [TestMethod]
    public void StaticSynchronizedMethod()
    {
        var method = Compile(AccessFlag.Static | AccessFlag.Synchronized, "m", "(I)I", (code, _) =>
        {
            var a = code.DefineLabel();

            code.Iload0().Ifeq(a);
            code.Iconst5().Ireturn();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.Iconst0().Ireturn();
        }).CreateDelegate<Func<int, int>>();
        method(1).Should().Be(5);
        Lib.Said.Should().Equal("lock", "unlock");
        Lib.Said.Clear();
        method.Invoking(m => m(0)).Should().Throw<Failure>();
        Lib.Said.Should().Equal("lock", "unlock");
        Lib.Said.Clear();
    }

    /// <summary>
    /// The same without a result.
    /// </summary>
    [TestMethod]
    public void StaticSynchronizedMethodWithoutResult()
    {
        Compile(AccessFlag.Static | AccessFlag.Synchronized, "m", "()V", (code, _) => code.InvokeStatic(Method("Lib", "work", "()V")).Return()).Cil.Should().Equal(
            "ldtoken Subject",
            "call Type.GetTypeFromHandle",
            "dup",
            "stloc 0",
            "call MonitorEnter",
            "try",
            "call Lib.work",
            "leave L0",
            "finally",
            "ldloc 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

}
