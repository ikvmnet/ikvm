using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Handlers for finally and synchronized, which become fault handlers. These throw the exception again by themselves, so they don't get
/// to see it.
/// </summary>
[TestClass]
public class FaultHandlerTests : CompilerTestBase
{

    /// <summary>
    /// javac copies the finally block to every exit.
    /// </summary>
    [TestMethod]
    public void TryCatchFinallyWithReturn()
    {
        Compile(AccessFlag.Public, "m", "()I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var e = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Istore1();
            code.MarkLabel(b);
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Iload1().Ireturn();
            code.MarkLabel(c);
            code.Astore1();
            code.IconstM1().Istore2();
            code.MarkLabel(d);
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Iload2().Ireturn();
            code.MarkLabel(e);
            code.Astore3();
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Aload3().Athrow();
            method.Catch(a, b, c, "java/lang/RuntimeException");
            method.Catch(a, b, e);
            method.Catch(c, d, e);
        }).Cil.Should().Equal(
            "try",
            "try",
            "ldarg 0",
            "callvirt Subject.getCount",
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
            "ldarg 0",
            "callvirt Subject.close",
            "endfinally",
            "end",
            "L0:",
            "ldarg 0",
            "callvirt Subject.close",
            "ldloc 0",
            "ret",
            "L2:",
            "try",
            "ldc.i4 -1",
            "stloc 1",
            "leave L3",
            "fault",
            "ldarg 0",
            "callvirt Subject.close",
            "endfinally",
            "end",
            "L3:",
            "ldarg 0",
            "callvirt Subject.close",
            "ldloc 1",
            "ret");
    }

    /// <summary>
    /// A try block in the handler leads out of it, so it isn't a fault handler.
    /// </summary>
    [TestMethod]
    public void HandlerWithOtherExit()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var e = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Pop();
            code.Return();
            code.MarkLabel(b);
            code.Astore1();
            code.MarkLabel(c);
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.MarkLabel(d);
            code.Aload1().Athrow();
            code.MarkLabel(e);
            code.Pop();
            code.Return();
            method.Catch(a, b, b);
            method.Catch(c, d, e, "java/lang/RuntimeException");
        }).Cil.Should().Equal(
            "try",
            "ldarg 0",
            "callvirt Subject.getCount",
            "pop",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "try",
            "ldarg 0",
            "callvirt Subject.close",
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
            "ldloc 1",
            "call UnmapException",
            "throw",
            "L4:",
            "ret",
            "L0:",
            "ret");
    }

    /// <summary>
    /// If the call in the handler throws, Java executes the handler once more.
    /// </summary>
    [TestMethod]
    public void HandlerThatProtectsItself()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Pop();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.Astore1();
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Aload1().Athrow();
            code.MarkLabel(d);
            method.Catch(a, b, c);
            method.Catch(c, d, c);
        }).Cil.Should().Equal(
            "try",
            "ldarg 0",
            "callvirt Subject.getCount",
            "pop",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L1:",
            "try",
            "ldloc 0",
            "stloc 1",
            "ldarg 0",
            "callvirt Subject.close",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// javac lets the handler protect its own first instruction. That can't throw, so it means nothing.
    /// </summary>
    [TestMethod]
    public void HandlerThatProtectsItsStore()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Pop();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.Astore1();
            code.MarkLabel(d);
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Aload1().Athrow();
            method.Catch(a, b, c);
            method.Catch(c, d, c);
        }).Cil.Should().Equal(
            "try",
            "ldarg 0",
            "callvirt Subject.getCount",
            "pop",
            "leave L0",
            "fault",
            "ldarg 0",
            "callvirt Subject.close",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The first instruction after the store can throw.
    /// </summary>
    [TestMethod]
    public void HandlerThatProtectsItsCall()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var c = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore0();
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Aload0().Athrow();
            method.Catch(a, b, h);
            method.Catch(h, c, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.fail",
            "leave L0",
            "fault",
            "call Lib.work",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Compilers for Java 1.4 and older write a finally block only once, as a subroutine. The handler also protects its call of the subroutine, which can't
    /// throw.
    /// </summary>
    [TestMethod]
    public void HandlerThatProtectsItsSubroutineCall()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var c = code.DefineLabel();
            var f = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Jsr(f);
            code.Return();
            code.MarkLabel(h);
            code.Astore0();
            code.Jsr(f);
            code.MarkLabel(c);
            code.Aload0().Athrow();
            code.MarkLabel(f);
            code.Astore1();
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Ret(1);
            method.Catch(a, b, h);
            method.Catch(h, c, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "call Lib.close",
            "endfinally",
            "end",
            "L0:",
            "call Lib.close",
            "leave L1",
            "L1:",
            "ret");
    }

    /// <summary>
    /// If the call in the handler throws, an outer handler looks at the first exception.
    /// </summary>
    [TestMethod]
    public void OuterHandlerUsesException()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.AconstNull().Astore1();
            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Pop();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.Astore1();
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Aload1().Athrow();
            code.MarkLabel(d);
            code.Pop();
            code.Aload1().InvokeStatic(Method("Lib", "log", "(Ljava/lang/Throwable;)V"));
            code.Return();
            method.Catch(a, b, c);
            method.Catch(a, d, d);
        }).Cil.Should().Equal(
            "try",
            "try",
            "ldarg 0",
            "callvirt Subject.getCount",
            "pop",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "leave L2",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "ldarg 0",
            "callvirt Subject.close",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L3",
            "end",
            "L3:",
            "ldloc 1",
            "call Lib.log",
            "leave L4",
            "L4:",
            "ret",
            "L2:",
            "ret");
    }

    /// <summary>
    /// A handler that only catches some exceptions isn't a fault handler.
    /// </summary>
    [TestMethod]
    public void HandlerForClassOfExceptions()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I"));
            code.MarkLabel(b);
            code.Pop();
            code.MarkLabel(c);
            code.Return();
            code.MarkLabel(d);
            code.Astore1();
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Aload1().Athrow();
            method.Catch(a, b, d, "java/lang/RuntimeException");
            method.Catch(b, c, d);
        }).Cil.Should().Equal(
            "try",
            "ldarg 0",
            "callvirt Subject.getCount",
            "stloc 0",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<JavaRuntimeException>",
            "dup",
            "brtrue L1",
            "rethrow",
            "L1:",
            "stloc 1",
            "leave L2",
            "end",
            "L0:",
            "try",
            "ldloc 0",
            "pop",
            "leave L3",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 1",
            "leave L2",
            "end",
            "L3:",
            "ret",
            "L2:",
            "ldloc 1",
            "stloc 2",
            "ldarg 0",
            "callvirt Subject.close",
            "ldloc 2",
            "call UnmapException",
            "throw");
    }

    /// <summary>
    /// The handler may branch back to its own beginning.
    /// </summary>
    [TestMethod]
    public void LoopAroundHandler()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Pop();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.Astore1();
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Ifeq(d);
            code.AconstNull().Goto(c);
            code.MarkLabel(d);
            code.Aload1().Athrow();
            method.Catch(a, b, c);
        }).Cil.Should().Equal(
            "try",
            "ldarg 0",
            "callvirt Subject.getCount",
            "pop",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "ret",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "ldarg 0",
            "callvirt Subject.getCount",
            "brfalse L2",
            "ldnull",
            "stloc 0",
            "br L1",
            "L2:",
            "ldloc 1",
            "call UnmapException",
            "throw");
    }

    /// <summary>
    /// An outer handler protects the try block, but not this handler. A fault handler would be in the outer block, too.
    /// </summary>
    [TestMethod]
    public void OuterHandlerDoesNotProtectHandler()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Pop();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.Astore1();
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Aload1().Athrow();
            code.MarkLabel(d);
            code.Pop();
            code.Return();
            method.Catch(a, b, c);
            method.Catch(a, b, d, "java/lang/RuntimeException");
        }).Cil.Should().Equal(
            "try",
            "try",
            "ldarg 0",
            "callvirt Subject.getCount",
            "pop",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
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
            "L0:",
            "ret",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "ldarg 0",
            "callvirt Subject.close",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "L3:",
            "ret");
    }

    /// <summary>
    /// The handler doesn't always throw the exception again.
    /// </summary>
    [TestMethod]
    public void HandlerThrowsOrReturns()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Pop();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.Astore1();
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Ifeq(d);
            code.Return();
            code.MarkLabel(d);
            code.Aload1().Athrow();
            method.Catch(a, b, c);
        }).Cil.Should().Equal(
            "try",
            "ldarg 0",
            "callvirt Subject.getCount",
            "pop",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "ret",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "ldarg 0",
            "callvirt Subject.getCount",
            "brfalse L2",
            "ret",
            "L2:",
            "ldloc 1",
            "call UnmapException",
            "throw");
    }

    /// <summary>
    /// A handler with a return.
    /// </summary>
    [TestMethod]
    public void HandlerWithReturn()
    {
        Compile("(I)I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var go = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(b);
            code.Iconst0().Ireturn();
            code.MarkLabel(h);
            code.Astore1();
            code.Iload0().Ifeq(go);
            code.Iconst1().Ireturn();
            code.MarkLabel(go);
            code.Aload1().Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.fail",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "ldc.i4 0",
            "ret",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "ldarg 0",
            "brfalse L2",
            "ldc.i4 1",
            "ret",
            "L2:",
            "ldloc 1",
            "call UnmapException",
            "throw");
    }

    /// <summary>
    /// Both copies of the finally block have its lines.
    /// </summary>
    [TestMethod]
    public void LinesOfBothCopies()
    {
        Settings = new() { EmitsSymbols = true };
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var e = code.DefineLabel();

            method.Line(1);
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            method.Line(4);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Goto(e);
            code.MarkLabel(h);
            code.Astore0();
            method.Line(4);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            method.Line(5);
            code.Aload0().Athrow();
            code.MarkLabel(e);
            method.Line(6);
            code.Return();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "// line 1",
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "// line 4",
            "call Lib.close",
            "// line 5",
            "endfinally",
            "end",
            "L0:",
            "// line 4",
            "call Lib.close",
            "// line 6",
            "leave L1",
            "L1:",
            "ret");
    }

    /// <summary>
    /// Something branches to the handler, so it is ordinary code, too.
    /// </summary>
    [TestMethod]
    public void BranchToHandler()
    {
        Compile("(Ljava/lang/Throwable;I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Iload1().Ifeq(a);
            code.Aload0().Goto(h);
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore0();
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload0().Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "ldarg 1",
            "brfalse L0",
            "ldarg 0",
            "stloc 0",
            "br L1",
            "L0:",
            "try",
            "call Lib.work",
            "leave L2",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L2:",
            "ret",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "call Lib.close",
            "ldloc 1",
            "call UnmapException",
            "throw");
    }

    /// <summary>
    /// Another try block follows the handler.
    /// </summary>
    [TestMethod]
    public void TryBlockAfterHandler()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var e = code.DefineLabel();
            var x = code.DefineLabel();
            var g = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Goto(e);
            code.MarkLabel(h);
            code.Astore0();
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload0().Athrow();
            code.MarkLabel(e);
            code.InvokeStatic(Method("Lib", "four", "()V"));
            code.MarkLabel(x);
            code.Return();
            code.MarkLabel(g);
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
            method.Catch(e, x, g, "java/lang/Exception");
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "call Lib.close",
            "endfinally",
            "end",
            "L0:",
            "try",
            "call Lib.four",
            "leave L1",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L2",
            "rethrow",
            "L2:",
            "pop",
            "leave L3",
            "end",
            "L1:",
            "ret",
            "L3:",
            "ret");
    }

    /// <summary>
    /// The handler throws the exception again in two places.
    /// </summary>
    [TestMethod]
    public void HandlerWithTwoExits()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var c = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore0();
            code.InvokeStatic(Method("Lib", "isOpen", "()Z")).Ifne(c);
            code.Aload0().Athrow();
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload0().Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "call Lib.isOpen",
            "brtrue L1",
            "endfinally",
            "L1:",
            "call Lib.close",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The outer try block is divided, and the handler is in its other half.
    /// </summary>
    [TestMethod]
    public void OuterBlockIsDivided()
    {
        Compile("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var x = code.DefineLabel();
            var h = code.DefineLabel();
            var i = code.DefineLabel();

            code.Iload0().Ifeq(x);
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(x);
            code.InvokeStatic(Method("Lib", "four", "()V"));
            code.Return();
            code.MarkLabel(h);
            code.Astore1();
            code.Iconst1().PutStatic(Field("Subject", "total", "I"));
            code.Aload1().Athrow();
            code.MarkLabel(i);
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
            method.Catch(a, i, i, "java/lang/Exception");
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "try",
            "try",
            "call Lib.work",
            "leave L1",
            "fault",
            "ldc.i4 1",
            "stsfld Subject.total",
            "endfinally",
            "end",
            "L1:",
            "leave L2",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L3",
            "rethrow",
            "L3:",
            "pop",
            "leave L4",
            "end",
            "L0:",
            "try",
            "call Lib.four",
            "leave L2",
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
            "ret",
            "L2:",
            "ret");
    }

    /// <summary>
    /// The same with a handler that calls a method, so that it isn't a fault handler. It is entered from the first half of the outer try block, and stands in
    /// the middle of the other half, which is divided there once more.
    /// </summary>
    [TestMethod]
    public void OuterBlockIsDividedAtHandler()
    {
        var method = Compile("(I)V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var otherHalf = code.DefineLabel();
            var handler = code.DefineLabel();
            var outerHandler = code.DefineLabel();

            code.Iload0().Ifeq(otherHalf);
            code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(end).Return();
            code.MarkLabel(otherHalf).InvokeStatic(Method("Lib", "work", "()V")).Return();
            code.MarkLabel(handler).Astore1().InvokeStatic(Method("Lib", "close", "()V")).Aload1().Athrow();
            code.MarkLabel(outerHandler).InvokeStatic(Method("Lib", "log", "(Ljava/lang/Throwable;)V")).Return();
            tables.Catch(start, end, handler);
            tables.Catch(start, outerHandler, outerHandler, "java/lang/Exception");
        });

        method.Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "try",
            "try",
            "call Lib.fail",
            "leave L1",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L2",
            "end",
            "L1:",
            "leave L3",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<JavaException>",
            "dup",
            "brtrue L4",
            "rethrow",
            "L4:",
            "stloc 1",
            "leave L5",
            "end",
            "L0:",
            "try",
            "call Lib.work",
            "leave L3",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<JavaException>",
            "dup",
            "brtrue L6",
            "rethrow",
            "L6:",
            "stloc 1",
            "leave L5",
            "end",
            "L2:",
            "try",
            "ldloc 0",
            "stloc 2",
            "call Lib.close",
            "ldloc 2",
            "call UnmapException",
            "throw",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<JavaException>",
            "dup",
            "brtrue L7",
            "rethrow",
            "L7:",
            "stloc 1",
            "leave L5",
            "end",
            "L5:",
            "ldloc 1",
            "call Lib.log",
            "leave L8",
            "L8:",
            "ret",
            "L3:",
            "ret");
        method.CreateDelegate<Action<int>>()(1);
        Lib.Said.Should().Equal("close", nameof(Failure));
        Lib.Said.Clear();
        method.CreateDelegate<Action<int>>()(0);
        Lib.Said.Should().Equal("work");
    }

    /// <summary>
    /// The exception is thrown again in an inner try block, which may catch it.
    /// </summary>
    [TestMethod]
    public void ExceptionIsThrownInInnerBlock()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var g = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore0();
            code.Goto(c);
            code.MarkLabel(g);
            code.Pop();
            code.Aload0().Athrow();
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload0().Athrow();
            code.MarkLabel(d);
            method.Catch(a, b, h);
            method.Catch(c, d, g, "java/lang/Exception");
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "ret",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "br L2",
            "L3:",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "L2:",
            "try",
            "call Lib.close",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L4",
            "rethrow",
            "L4:",
            "pop",
            "leave L3",
            "end",
            "ldnull",
            "throw");
    }

    /// <summary>
    /// The handler is executed again and again.
    /// </summary>
    [TestMethod]
    public void HandlerThatProtectsItsThrow()
    {
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var h = code.DefineLabel();
            var e = code.DefineLabel();
            var z = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Goto(e);
            code.MarkLabel(h);
            code.Aload0().MonitorExit();
            code.Athrow();
            code.MarkLabel(e);
            code.InvokeStatic(Method("Lib", "four", "()V"));
            code.Return();
            code.MarkLabel(z);
            method.Catch(a, z, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L1:",
            "try",
            "ldloc 0",
            "ldarg 0",
            "call MonitorExit",
            "call UnmapException",
            "throw",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "try",
            "call Lib.four",
            "leave L2",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L2:",
            "ret");
    }

    /// <summary>
    /// Either exception may be thrown.
    /// </summary>
    [TestMethod]
    public void FaultHandlerInFaultHandler()
    {
        Compile("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var h = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var i = code.DefineLabel();
            var x = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Return();
            code.MarkLabel(h);
            code.Astore1();
            code.MarkLabel(b);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.MarkLabel(c);
            code.Aload1().Athrow();
            code.MarkLabel(i);
            code.Astore2();
            code.Iload0().Ifeq(x);
            code.Aload1().Athrow();
            code.MarkLabel(x);
            code.Aload2().Athrow();
            method.Catch(a, h, h);
            method.Catch(b, c, i);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "try",
            "call Lib.close",
            "leave L2",
            "fault",
            "ldarg 0",
            "brfalse L3",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "L3:",
            "endfinally",
            "end",
            "L2:",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The handler stores something in a local variable.
    /// </summary>
    [TestMethod]
    public void HandlerWithLocalVariable()
    {
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Return();
            code.MarkLabel(h);
            code.Astore1();
            code.Aload0().Astore2();
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload1().Athrow();
            method.Catch(a, h, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "ldarg 0",
            "pop",
            "call Lib.close",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The first instruction after the handler is a branch.
    /// </summary>
    [TestMethod]
    public void HandlerBeforeBranch()
    {
        Compile("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var h = code.DefineLabel();
            var e = code.DefineLabel();
            var x = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Goto(e);
            code.MarkLabel(h);
            code.Astore1();
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload1().Athrow();
            code.MarkLabel(e);
            code.Goto(x);
            code.MarkLabel(x);
            code.Return();
            method.Catch(a, h, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "call Lib.close",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// An outer handler loads the variable in which this one has stored the exception.
    /// </summary>
    [TestMethod]
    public void OuterHandlerUsesLocal0()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.AconstNull().Astore0();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.Astore0();
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload0().Athrow();
            code.MarkLabel(d);
            code.Pop();
            code.Aload0().InvokeStatic(Method("Lib", "log", "(Ljava/lang/Throwable;)V"));
            code.Return();
            method.Catch(a, b, c);
            method.Catch(a, d, d);
        }).Cil.Should().Equal(
            "try",
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "leave L2",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "call Lib.close",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L3",
            "end",
            "L3:",
            "ldloc 1",
            "call Lib.log",
            "leave L4",
            "L4:",
            "ret",
            "L2:",
            "ret");
    }

    /// <summary>
    /// try, catch and finally in a loop with break.
    /// </summary>
    [TestMethod]
    public void TryCatchFinallyInLoop()
    {
        var method = Compile("(I)I", (code, method) =>
        {
            var loop = code.DefineLabel();
            var a = code.DefineLabel();
            var even = code.DefineLabel();
            var b = code.DefineLabel();
            var caught = code.DefineLabel();
            var c = code.DefineLabel();
            var cleanUp = code.DefineLabel();
            var next = code.DefineLabel();
            var done = code.DefineLabel();

            code.Iconst0().Istore1();
            code.MarkLabel(loop);
            code.Iload1().Iload0().IfIcmpge(done);
            code.MarkLabel(a);
            code.Iload1().Iconst2().Irem().Ifeq(even);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(even);
            code.Ldc(String("even")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.MarkLabel(b);
            code.Ldc(String("finally")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.Goto(next);
            code.MarkLabel(caught);
            code.Pop();
            code.Ldc(String("caught")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.MarkLabel(c);
            code.Ldc(String("finally")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.Goto(next);
            code.MarkLabel(cleanUp);
            code.Astore2();
            code.Ldc(String("finally")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.Aload2().Athrow();
            code.MarkLabel(next);
            code.Iinc(1, 1);
            code.Goto(loop);
            code.MarkLabel(done);
            code.Iload1().Ireturn();
            method.Catch(a, b, caught, "Failure");
            method.Catch(a, b, cleanUp);
            method.Catch(caught, c, cleanUp);
        }).CreateDelegate<Func<int, int>>();
        method(0).Should().Be(0);
        method(1).Should().Be(1);
        Lib.Said.Should().Equal("even", "finally");
        Lib.Said.Clear();
        method(3).Should().Be(3);
        Lib.Said.Should().Equal("even", "finally", "caught", "finally", "even", "finally");
        Lib.Said.Clear();
    }

    /// <summary>
    /// The finally block has a try block with a finally block itself.
    /// </summary>
    [TestMethod]
    public void TryBlockInFinallyBlock()
    {
        var method = Compile("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var i = code.DefineLabel();
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore1();
            code.Ldc(String("first")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "failOtherwise", "()V"));
            code.MarkLabel(d);
            code.Goto(end);
            code.MarkLabel(i);
            code.Astore2();
            code.Ldc(String("inner")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.Iload0().Ifeq(other);
            code.Aload1().Athrow();
            code.MarkLabel(other);
            code.Aload2().Athrow();
            code.MarkLabel(end);
            code.Aload1().Athrow();
            method.Catch(a, b, h);
            method.Catch(c, d, i);
        }).CreateDelegate<Action<int>>();
        method.Invoking(m => m(0)).Should().Throw<JavaRuntimeException>();
        Lib.Said.Should().Equal("first", "inner");
        Lib.Said.Clear();
        method.Invoking(m => m(1)).Should().Throw<Failure>();
        Lib.Said.Should().Equal("first", "inner");
        Lib.Said.Clear();
    }

    /// <summary>
    /// The outer handler looks at the exception.
    /// </summary>
    [TestMethod]
    public void OnlyInnerHandlerIsFaultHandler()
    {
        Compile("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var i = code.DefineLabel();
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore1();
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(d);
            code.Goto(end);
            code.MarkLabel(i);
            code.Astore2();
            code.Iload0().Ifeq(other);
            code.Aload1().Athrow();
            code.MarkLabel(other);
            code.Aload2().Athrow();
            code.MarkLabel(end);
            code.Aload1().Athrow();
            method.Catch(a, b, h);
            method.Catch(c, d, i);
        }).Cil.Should().Equal(
            "try",
            "call Lib.fail",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "ret",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "try",
            "call Lib.work",
            "leave L2",
            "fault",
            "ldarg 0",
            "brfalse L3",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "L3:",
            "endfinally",
            "end",
            "L2:",
            "ldloc 1",
            "call UnmapException",
            "throw");
    }

    /// <summary>
    /// The handler needs more of the evaluation stack than all other code.
    /// </summary>
    [TestMethod]
    public void HandlerWithDeeperStack()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore0();
            code.Iconst0().Iconst0().Iconst0().Iconst0().Iconst0().Iconst0().InvokeStatic(Method("Lib", "six", "(IIIIII)V"));
            code.Aload0().Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.fail",
            "leave L0",
            "fault",
            "ldc.i4 0",
            "ldc.i4 0",
            "ldc.i4 0",
            "ldc.i4 0",
            "ldc.i4 0",
            "ldc.i4 0",
            "call Lib.six",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The handler stands before its try block in the Java code.
    /// </summary>
    [TestMethod]
    public void HandlerBeforeTryBlock()
    {
        Settings = new() { EmitsSymbols = true };
        Compile("()V", (code, method) =>
        {
            var h = code.DefineLabel();
            var a = code.DefineLabel();
            var z = code.DefineLabel();

            method.Line(1);
            code.Goto(a);
            code.MarkLabel(h);
            method.Line(2);
            code.Astore0();
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.Aload0().Athrow();
            code.MarkLabel(a);
            method.Line(3);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Return();
            code.MarkLabel(z);
            method.Catch(a, z, h);
        }).Cil.Should().Equal(
            "// line 1",
            "try",
            "// line 3",
            "call Lib.work",
            "leave L0",
            "fault",
            "// line 2",
            "call Lib.one",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The same with an outer try block that contains both.
    /// </summary>
    [TestMethod]
    public void HandlerBeforeTryBlockInOuterBlock()
    {
        Compile("()V", (code, method) =>
        {
            var h = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var x = code.DefineLabel();

            code.Goto(a);
            code.MarkLabel(h);
            code.Astore0();
            code.Iconst1().PutStatic(Field("Subject", "total", "I"));
            code.Aload0().Athrow();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(x);
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
            method.Catch(h, b, x, "java/lang/Exception");
        }).Cil.Should().Equal(
            "try",
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "ldc.i4 1",
            "stsfld Subject.total",
            "endfinally",
            "end",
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
            "ret",
            "L2:",
            "ret");
    }

    /// <summary>
    /// An outer try block contains only a part of the handler's try block.
    /// </summary>
    [TestMethod]
    public void OuterBlockContainsFirstHalf()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var m = code.DefineLabel();
            var x = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore0();
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(m);
            code.Aload0().Athrow();
            code.MarkLabel(x);
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
            method.Catch(a, m, x, "java/lang/Exception");
        }).Cil.Should().Equal(
            "try",
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "leave L2",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "call Lib.one",
            "leave L3",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L4",
            "rethrow",
            "L4:",
            "pop",
            "leave L5",
            "end",
            "L3:",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "L5:",
            "ret",
            "L2:",
            "ret");
    }

    /// <summary>
    /// An outer try block ends where the handler begins.
    /// </summary>
    [TestMethod]
    public void OuterBlockEndsAtHandler()
    {
        Compile("(Ljava/lang/Throwable;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var x = code.DefineLabel();
            var m = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore0();
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.Goto(m);
            code.MarkLabel(x);
            code.Pop();
            code.MarkLabel(m);
            code.Aload0().Athrow();
            method.Catch(a, b, h);
            method.Catch(a, x, x, "java/lang/Exception");
        }).Cil.Should().Equal(
            "try",
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "leave L2",
            "L1:",
            "ldloc 0",
            "starg 0",
            "call Lib.one",
            "leave L3",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L4",
            "rethrow",
            "L4:",
            "pop",
            "leave L5",
            "end",
            "L5:",
            "L3:",
            "ldarg 0",
            "call UnmapException",
            "throw",
            "L2:",
            "ret");
    }

    /// <summary>
    /// Eclipse lets a try block reach up to the athrow of its own handler.
    /// </summary>
    [TestMethod]
    public void ProtectedAthrow()
    {
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var t = code.DefineLabel();
            var z = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Aload0().MonitorExit();
            code.MarkLabel(t);
            code.Athrow();
            code.MarkLabel(z);
            method.Catch(a, b, h);
            method.Catch(t, z, t);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "ret",
            "L1:",
            "ldloc 0",
            "ldarg 0",
            "call MonitorExit",
            "stloc 0",
            "L2:",
            "try",
            "ldloc 0",
            "call UnmapException",
            "throw",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L2",
            "end",
            "ldnull",
            "throw");
    }

    /// <summary>
    /// A block ends where another one with a fault handler begins.
    /// </summary>
    [TestMethod]
    public void OuterBlockEndsWhereBlockBegins()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var x = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Return();
            code.MarkLabel(h);
            code.Astore0();
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload0().Athrow();
            code.MarkLabel(x);
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
            method.Catch(b, h, x, "java/lang/Exception");
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "call Lib.close",
            "endfinally",
            "end",
            "L0:",
            "try",
            "call Lib.close",
            "leave L1",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L2",
            "rethrow",
            "L2:",
            "pop",
            "leave L3",
            "end",
            "L3:",
            "ret",
            "L1:",
            "ret");
    }

    /// <summary>
    /// The handler has a try block of its own, as for a resource that is closed.
    /// </summary>
    [TestMethod]
    public void TryBlockInHandler()
    {
        Compile("(Ljava/lang/Throwable;Ljava/lang/Exception;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var x = code.DefineLabel();
            var r = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Astore0();
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.MarkLabel(d);
            code.Goto(r);
            code.MarkLabel(x);
            code.Astore1();
            code.MarkLabel(r);
            code.Aload0().Athrow();
            method.Catch(a, b, h);
            method.Catch(c, d, x, "java/lang/Exception");
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "try",
            "call Lib.close",
            "leave L1",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L2",
            "rethrow",
            "L2:",
            "pop",
            "leave L3",
            "end",
            "L1:",
            "br L4",
            "L3:",
            "L4:",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The handler has a try block of its own, and throws its argument unless that is null. If that happens in the try block, and the handler calls a method,
    /// it isn't a fault handler: the stack of the code that threw has to be free then. With the first compiler it isn't one either, even if nothing is called.
    /// </summary>
    /// <param name="throwsInTryBlock">Whether the athrow is in the try block of the handler. Otherwise it stands before it.</param>
    /// <param name="invokesMethod">Whether the handler calls a method. Otherwise it stores something in a field.</param>
    [TestMethod]
    [DataRow(true, true)]
    [DataRow(true, false)]
    [DataRow(false, true)]
    public void HandlerWithThrowAndTryBlock(bool throwsInTryBlock, bool invokesMethod)
    {
        var method = Compile("(LFailure;)V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();
            var beforeThrow = code.DefineLabel();
            var afterThrow = code.DefineLabel();
            var innerHandler = code.DefineLabel();
            var rethrow = code.DefineLabel();

            code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(end).Return();
            code.MarkLabel(handler).Astore1();
            code.MarkLabel(beforeThrow).Aload0().IfNull(afterThrow).Aload0().Athrow();
            code.MarkLabel(afterThrow);
            if (invokesMethod)
                code.InvokeStatic(Method("Lib", "close", "()V"));
            else
                code.Iconst1().PutStatic(Field("Subject", "total", "I"));

            code.Goto(rethrow);
            code.MarkLabel(innerHandler).Pop();
            code.MarkLabel(rethrow).Aload1().Athrow();
            tables.Catch(start, end, handler);
            tables.Catch(throwsInTryBlock ? beforeThrow : afterThrow, innerHandler, innerHandler, "java/lang/RuntimeException");
        });

        method.Cil.Contains("fault").Should().Be(!throwsInTryBlock || !invokesMethod);

        var execute = method.CreateDelegate<Action<Failure?>>();
        var other = new Failure("other");
        execute.Invoking(m => m(null)).Should().Throw<Failure>().WithMessage("failed");
        Lib.Said.Should().HaveCount(invokesMethod ? 1 : 0);
        execute.Invoking(m => m(other)).Should().Throw<Failure>().WithMessage(throwsInTryBlock ? "failed" : "other");
        Lib.Said.Should().HaveCount(invokesMethod ? 1 : 0);
    }

    /// <summary>
    /// The handler calls a method and has an athrow before its try block already. The one in the try block still counts, unless it can't be executed.
    /// </summary>
    /// <param name="isReachable">Whether the athrow in the try block can be executed.</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void HandlerWithCallBeforeTryBlock(bool isReachable)
    {
        var method = Compile("(LFailure;LFailure;)V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();
            var innerStart = code.DefineLabel();
            var innerHandler = code.DefineLabel();
            var rethrow = code.DefineLabel();

            code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(end).Return();
            code.MarkLabel(handler).Astore2().InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload0().IfNull(innerStart).Aload0().Athrow();
            code.MarkLabel(innerStart).Aload1().IfNull(rethrow);
            if (!isReachable)
                code.Goto(rethrow);

            code.Aload1().Athrow();
            code.MarkLabel(innerHandler).Pop();
            code.MarkLabel(rethrow).Aload2().Athrow();
            tables.Catch(start, end, handler);
            tables.Catch(innerStart, innerHandler, innerHandler, "java/lang/RuntimeException");
        });

        method.Cil.Contains("fault").Should().Be(!isReachable);

        var execute = method.CreateDelegate<Action<Failure?, Failure?>>();
        execute.Invoking(m => m(null, new Failure("second"))).Should().Throw<Failure>().WithMessage("failed");
        execute.Invoking(m => m(new Failure("first"), null)).Should().Throw<Failure>().WithMessage("first");
        Lib.Said.Should().Equal("close", "close");
    }

    /// <summary>
    /// Nothing branches there, but a class file may have more frames than it needs.
    /// </summary>
    [TestMethod]
    public void StackMapFrameBeforeAthrow()
    {
        Version = ClassFormatVersion.Java8;
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            method.Frame(["java/lang/Object"], "java/lang/Throwable");
            code.Astore1();
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.Aload1();
            method.Frame(["java/lang/Object", "java/lang/Throwable"], "java/lang/Throwable");
            code.Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "call Lib.one",
            "endfinally",
            "end",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Eclipse leaves the exception on the stack while it releases the lock. With a frame in between, the value has to be there.
    /// </summary>
    [TestMethod]
    public void StackMapFramesInHandlerOfEclipse()
    {
        Version = ClassFormatVersion.Java8;
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            method.Frame(["java/lang/Object"], "java/lang/Throwable");
            code.Aload0();
            method.Frame(["java/lang/Object"], "java/lang/Throwable", "java/lang/Object");
            code.MonitorExit();
            method.Frame(["java/lang/Object"], "java/lang/Throwable");
            code.Athrow();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "ret",
            "L1:",
            "ldloc 0",
            "ldarg 0",
            "call MonitorExit",
            "call UnmapException",
            "throw");
    }

    /// <summary>
    /// Only the code between the protected ranges can be reached.
    /// </summary>
    [TestMethod]
    public void UnreachableTryBlocks()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var h = code.DefineLabel();

            code.Goto(b);
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "two", "()V"));
            code.MarkLabel(h);
            code.Pop();
            code.Return();
            method.Catch(a, b, h, "Failure");
            method.Catch(c, h, h, "Failure");
        }).Cil.Should().Equal(
            "ret");
    }

    /// <summary>
    /// The same with a handler that would be a fault handler.
    /// </summary>
    [TestMethod]
    public void UnreachableFaultHandler()
    {
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var i = code.DefineLabel();

            code.Goto(b);
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(b);
            code.Goto(b);
            code.MarkLabel(h);
            code.Aload0().MonitorExit();
            code.MarkLabel(i);
            code.Athrow();
            method.Catch(a, b, h);
            method.Catch(h, i, h);
        }).Cil.Should().Equal(
            "L0:",
            "br L0");
    }

    /// <summary>
    /// The evaluation stack only has to be empty at the borders of the block, not at a merge point in it.
    /// </summary>
    [TestMethod]
    public void ConditionalValueInTryBlock()
    {
        Compile("(I)I", (code, method) =>
        {
            var a = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Bipush(7).Iload0().Ifeq(b);
            code.MarkLabel(a);
            code.Iload0().Ifeq(c);
            code.Iconst1().Goto(d);
            code.MarkLabel(c);
            code.Iconst2();
            code.MarkLabel(d);
            code.InvokeStatic(Method("Lib", "get", "(I)I")).Iadd();
            code.MarkLabel(b);
            code.Ireturn();
            code.MarkLabel(h);
            code.Pop();
            code.Iconst0().Ireturn();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "ldc.i4 7",
            "ldarg 0",
            "brtrue L0",
            "stloc 0",
            "br L1",
            "L0:",
            "pop",
            "try",
            "ldc.i4 7",
            "ldarg 0",
            "brfalse L2",
            "ldc.i4 1",
            "br L3",
            "L2:",
            "ldc.i4 2",
            "L3:",
            "call Lib.get",
            "add",
            "stloc 0",
            "leave L1",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L4",
            "end",
            "L1:",
            "ldloc 0",
            "ret",
            "L4:",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// Groovy leaves a branch after the handler that leads into it. It can never be executed, so it doesn't count.
    /// </summary>
    [TestMethod]
    public void UnreachableBranchIntoHandler()
    {
        Compile("()I", (code, method) =>
        {
            var a = code.DefineLabel();
            var h = code.DefineLabel();
            var t = code.DefineLabel();
            var x = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "next", "()I")).Ireturn();
            code.Goto(x);
            code.MarkLabel(h);
            code.Astore1();
            code.Aload1();
            code.MarkLabel(t);
            code.Athrow();
            code.MarkLabel(x);
            code.Goto(t);
            method.Catch(a, h, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.next",
            "stloc 0",
            "leave L0",
            "fault",
            "endfinally",
            "end",
            "L0:",
            "ldloc 0",
            "ret");
    }

    /// <summary>
    /// The handler calls a subroutine that either throws the exception again or returns.
    /// </summary>
    [TestMethod]
    public void HandlerWithSubroutine()
    {
        Compile("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var h = code.DefineLabel();
            var b = code.DefineLabel();
            var t = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.Return();
            code.MarkLabel(h);
            code.Astore1();
            code.Jsr(b);
            code.Return();
            code.MarkLabel(b);
            code.Astore2();
            code.Iload0().Ifeq(t);
            code.Ret(2);
            code.MarkLabel(t);
            code.Aload1().Athrow();
            method.Catch(a, h, h);
        }).Cil.Should().Equal(
            "try",
            "call Lib.one",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "ldarg 0",
            "brfalse L2",
            "br L3",
            "L2:",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "L3:",
            "ret",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The first athrow is never executed. Another handler uses the exception, so it has to be stored.
    /// </summary>
    [TestMethod]
    public void UnreachableAthrow()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var h = code.DefineLabel();
            var x = code.DefineLabel();
            var o = code.DefineLabel();

            code.AconstNull().Astore1();
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.Return();
            code.MarkLabel(h);
            code.Astore1();
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Goto(x);
            code.Aload1().Athrow();
            code.MarkLabel(x);
            code.Aload1().Athrow();
            code.MarkLabel(o);
            code.Pop();
            code.Aload1().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            code.Return();
            method.Catch(a, h, h);
            method.Catch(a, o, o, "java/lang/Throwable");
        }).Cil.Should().Equal(
            "try",
            "try",
            "call Lib.one",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "call Lib.close",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L2",
            "end",
            "L2:",
            "ldloc 1",
            "call Lib.use",
            "leave L3",
            "L3:",
            "ret",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The exception stays on the stack while the handler computes something and calls methods. In .NET it isn't there, and is thrown again all the same.
    /// </summary>
    [TestMethod]
    public void ExceptionOnStackDuringCalls()
    {
        var compiled = Compile("(I)I", (code, method) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(end).Iconst0().Ireturn();
            code.MarkLabel(handler);
            code.Iload0().Iconst1().Iadd().InvokeStatic(Method("Lib", "say", "(I)V"));
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Athrow();
            method.Catch(start, end, handler);
        });

        compiled.Cil.Should().Equal(
            "try",
            "call Lib.fail",
            "leave L0",
            "fault",
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "call Lib.say",
            "call Lib.close",
            "endfinally",
            "end",
            "L0:",
            "ldc.i4 0",
            "ret");
        FluentActions.Invoking(() => compiled.CreateDelegate<Func<int, int>>()(6)).Should().Throw<Failure>();
        Lib.Said.Should().Equal("7", "close");
    }

}
