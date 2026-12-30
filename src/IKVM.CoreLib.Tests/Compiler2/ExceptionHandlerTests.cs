using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Try blocks and catch handlers.
/// </summary>
[TestClass]
public class ExceptionHandlerTests : CompilerTestBase
{

    /// <summary>
    /// A try block can't be left with ret, so the result is stored, and the method returns after all blocks.
    /// </summary>
    [TestMethod]
    public void ReturnFromTryBlock()
    {
        Compile(AccessFlag.Public, "m", "()I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I")).Ireturn();
            code.MarkLabel(b);
            code.Pop();
            code.Iconst0().Ireturn();
            method.Catch(a, b, b, "java/lang/RuntimeException");
        }).Cil.Should().Equal(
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
            "L2:",
            "ldc.i4 0",
            "ret",
            "L0:",
            "ldloc 0",
            "ret");
    }

    /// <summary>
    /// One handler returns the exception, one only stores it, and one drops it.
    /// </summary>
    [TestMethod]
    public void ExceptionIsStoredOnlyIfUsed()
    {
        Compile("()Ljava/lang/Object;", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var used = code.DefineLabel();
            var stored = code.DefineLabel();
            var dropped = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(b);
            code.InvokeStatic(Method("Lib", "two", "()V"));
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "three", "()V"));
            code.MarkLabel(d);
            code.AconstNull().Areturn();
            code.MarkLabel(used);
            code.Astore0();
            code.Aload0().Areturn();
            code.MarkLabel(stored);
            code.Astore0();
            code.AconstNull().Areturn();
            code.MarkLabel(dropped);
            code.Pop();
            code.AconstNull().Areturn();
            method.Catch(a, b, used, "Failure");
            method.Catch(b, c, stored, "Failure");
            method.Catch(c, d, dropped, "Failure");
        }).Cil.Should().Equal(
            "try",
            "call Lib.one",
            "leave L0",
            "catch Failure",
            "ldc.i4 1",
            "call MapException<Failure>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "try",
            "call Lib.two",
            "leave L2",
            "catch Failure",
            "pop",
            "leave L3",
            "end",
            "L2:",
            "try",
            "call Lib.three",
            "leave L4",
            "catch Failure",
            "pop",
            "leave L5",
            "end",
            "L4:",
            "ldnull",
            "ret",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "ldloc 1",
            "ret",
            "L3:",
            "ldnull",
            "ret",
            "L5:",
            "ldnull",
            "ret");
    }

    /// <summary>
    /// Objects of two classes are on the operand stack where a try block begins.
    /// </summary>
    [TestMethod]
    public void ObjectsMergeBeforeTryBlock()
    {
        Compile("(ILB;LC;)V", (code, method) =>
        {
            var other = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var e = code.DefineLabel();

            code.Iload0().Ifeq(other);
            code.Aload1().Goto(c);
            code.MarkLabel(other);
            code.Aload2();
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "useA", "(LA;)V"));
            code.MarkLabel(d);
            code.Return();
            code.MarkLabel(e);
            code.Pop();
            code.Return();
            method.Catch(c, d, e);
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldarg 1",
            "stloc 0",
            "br L1",
            "L0:",
            "ldarg 2",
            "stloc 0",
            "L1:",
            "try",
            "ldloc 0",
            "call Lib.useA",
            "leave L2",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L3",
            "end",
            "L2:",
            "ret",
            "L3:",
            "ret");
    }

    /// <summary>
    /// A conditional branch leads to the next instruction, and two try blocks begin there. It does nothing, so only its operand is popped.
    /// </summary>
    /// <remarks>
    /// With the branch, this test would end the process on .NET 9 to 11, because <see cref="TestCodeGenerator"/> doesn't write a nop after it as the
    /// emitter of the runtime does.
    /// </remarks>
    [TestMethod]
    public void BranchOverNothingBeforeTryBlocks()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Iload1().Ifeq(a);
            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.Pop();
            code.Return();
            method.Catch(a, b, c, "java/lang/RuntimeException");
            method.Catch(a, b, c, "java/lang/Exception");
        }).Cil.Should().Equal(
            "ldarg 1",
            "pop",
            "try",
            "try",
            "ldarg 0",
            "callvirt Subject.close",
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
            "catch Exception",
            "ldc.i4 2",
            "call MapException<JavaException>",
            "dup",
            "brtrue L3",
            "rethrow",
            "L3:",
            "pop",
            "leave L2",
            "end",
            "L0:",
            "ret",
            "L2:",
            "ret");
    }

    /// <summary>
    /// .NET only allows to enter a try block through its first instruction, so a branch into the middle divides the block.
    /// </summary>
    [TestMethod]
    public void BranchIntoTryBlock()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var middle = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Iload1().Ifeq(middle);
            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.MarkLabel(middle);
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.Pop();
            code.Return();
            method.Catch(a, b, c, "java/lang/RuntimeException");
        }).Cil.Should().Equal(
            "ldarg 1",
            "brfalse L0",
            "try",
            "ldarg 0",
            "callvirt Subject.close",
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
            "try",
            "ldarg 0",
            "callvirt Subject.close",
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
            "ret",
            "L2:",
            "ret");
    }

    /// <summary>
    /// The evaluation stack has to be empty where a try block begins.
    /// </summary>
    [TestMethod]
    public void ValueOnStackBeforeTryBlock()
    {
        Compile(AccessFlag.Public, "m", "()I", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Bipush(7);
            code.MarkLabel(a);
            code.Aload0().InvokeVirtual(Method("Subject", "getCount", "()I"));
            code.MarkLabel(b);
            code.Iadd().Ireturn();
            code.MarkLabel(c);
            code.Pop();
            code.Iconst0().Ireturn();
            method.Catch(a, b, c, "java/lang/RuntimeException");
        }).Cil.Should().Equal(
            "ldc.i4 7",
            "pop",
            "try",
            "ldc.i4 7",
            "ldarg 0",
            "callvirt Subject.getCount",
            "stloc 0",
            "pop",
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
            "ldc.i4 7",
            "ldloc 0",
            "add",
            "ret",
            "L2:",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// Both handlers have to find the value that is stored in the inner try block.
    /// </summary>
    [TestMethod]
    public void StoreInTwoTryBlocks()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.MarkLabel(a);
            code.Iinc(1, 1);
            code.Iconst2().Istore1();
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            code.Pop();
            code.Aload0().Iload1().PutField(Field("Subject", "size", "I"));
            code.Return();
            code.MarkLabel(d);
            code.Pop();
            code.Aload0().Iload1().PutField(Field("Subject", "count", "I"));
            code.Return();
            method.Catch(a, b, c, "java/lang/RuntimeException");
            method.Catch(a, b, d);
        }).Cil.Should().Equal(
            "try",
            "try",
            "ldarg 1",
            "ldc.i4 1",
            "add",
            "starg 1",
            "ldc.i4 2",
            "starg 1",
            "ldarg 0",
            "callvirt Subject.close",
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
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L3",
            "end",
            "L0:",
            "ret",
            "L2:",
            "ldarg 0",
            "ldarg 1",
            "stfld Subject.size",
            "ret",
            "L3:",
            "ldarg 0",
            "ldarg 1",
            "stfld Subject.count",
            "ret");
    }

    /// <summary>
    /// A branch into the middle of a block divides it where an inner block begins.
    /// </summary>
    [TestMethod]
    public void TryBlockBeginsWhereOuterOneIsDivided()
    {
        Compile("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var m = code.DefineLabel();
            var c = code.DefineLabel();
            var h = code.DefineLabel();
            var z = code.DefineLabel();

            code.Iload0().Ifeq(m);
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(m);
            code.InvokeStatic(Method("Lib", "two", "()V"));
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "three", "()V"));
            code.Return();
            code.MarkLabel(h);
            code.Pop();
            code.InvokeStatic(Method("Lib", "four", "()V"));
            code.Return();
            code.MarkLabel(z);
            code.Pop();
            code.Return();
            method.Catch(m, c, h, "java/lang/Exception");
            method.Catch(a, z, z, "java/lang/Throwable");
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
            "try",
            "call Lib.two",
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
            "L2:",
            "call Lib.three",
            "leave L5",
            "L4:",
            "call Lib.four",
            "leave L5",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L1",
            "end",
            "L1:",
            "ret",
            "L5:",
            "ret");
    }

    /// <summary>
    /// The handler of a try block is the athrow at its own end.
    /// </summary>
    [TestMethod]
    public void HandlerIsAthrow()
    {
        Compile("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var h = code.DefineLabel();
            var x = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Return();
            code.MarkLabel(h);
            code.Aload0().MonitorExit();
            code.MarkLabel(x);
            code.Athrow();
            method.Catch(a, h, h);
            method.Catch(h, x, x);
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
            "stloc 0",
            "leave L2",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L2",
            "end",
            "L2:",
            "ldloc 0",
            "call UnmapException",
            "throw",
            "L0:",
            "ret");
    }

    /// <summary>
    /// A handler that throws another exception than the one that it has caught.
    /// </summary>
    [TestMethod]
    public void HandlerThrowsAnotherException()
    {
        Compile("(LFailure;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Return();
            code.MarkLabel(h);
            code.Astore1();
            code.Aload0().Astore1();
            code.Aload1().Athrow();
            method.Catch(a, h, h);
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
            "L1:",
            "ldarg 0",
            "stloc 0",
            "ldloc 0",
            "call UnmapException",
            "throw",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The code ends with a try block.
    /// </summary>
    [TestMethod]
    public void TryBlockAtEndOfCode()
    {
        var method = Compile("(I)I", (code, method) =>
        {
            var s = code.DefineLabel();
            var h = code.DefineLabel();
            var b = code.DefineLabel();
            var end = code.DefineLabel();

            code.Jsr(s);
            code.Goto(b);
            code.MarkLabel(s);
            code.Astore1();
            code.Ret(1);
            code.MarkLabel(h);
            code.Pop();
            code.Bipush(7).Ireturn();
            code.MarkLabel(b);
            code.Iload0().Iconst2().Idiv().Ireturn();
            code.MarkLabel(end);
            method.Catch(b, end, h, "java/lang/Exception");
        }).CreateDelegate<Func<int, int>>();
        method(10).Should().Be(5);
    }

    /// <summary>
    /// No instruction leaves the last try block, so nothing follows it.
    /// </summary>
    [TestMethod]
    public void TryBlockWithoutExit()
    {
        var method = Compile("(I)I", (code, method) =>
        {
            var x = code.DefineLabel();
            var h = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Goto(a);
            code.MarkLabel(x);
            code.Iload0().Ireturn();
            code.MarkLabel(h);
            code.Pop();
            code.Bipush(7).Ireturn();
            code.MarkLabel(a);
            code.Iload0().Iconst2().Idiv().Istore0();
            code.Goto(x);
            code.MarkLabel(b);
            method.Catch(a, b, h, "java/lang/Exception");
        }).CreateDelegate<Func<int, int>>();
        method(10).Should().Be(5);
    }

    /// <summary>
    /// A handler inside of try and finally goes on with a loop without leaving the outer block, or the finally block would be executed
    /// each time.
    /// </summary>
    [TestMethod]
    public void HandlerContinuesLoopInTryBlock()
    {
        var method = Compile("(I)V", (code, method) =>
        {
            var loop = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();
            var end = code.DefineLabel();
            var c = code.DefineLabel();
            var f = code.DefineLabel();

            code.MarkLabel(loop);
            code.Iload0().Ifeq(end);
            code.Iinc(0, -1);
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(b);
            code.Goto(loop);
            code.MarkLabel(h);
            code.Pop();
            code.Goto(loop);
            code.MarkLabel(end);
            code.Ldc(String("done")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.MarkLabel(c);
            code.Ldc(String("closed")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.Return();
            code.MarkLabel(f);
            code.Astore1();
            code.Ldc(String("closed")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.Aload1().Athrow();
            method.Catch(a, b, h, "Failure");
            method.Catch(loop, c, f);
        }).CreateDelegate<Action<int>>();
        method(0);
        Lib.Said.Should().Equal("done", "closed");
        Lib.Said.Clear();
        method(3);
        Lib.Said.Should().Equal("done", "closed");
        Lib.Said.Clear();
    }

    /// <summary>
    /// The handler loads a local variable whose type depends on the try block, which stands after the handler.
    /// </summary>
    [TestMethod]
    public void HandlerBeforeTryBlock()
    {
        Compile("(Ljava/lang/String;)Ljava/lang/Object;", (code, method) =>
        {
            var h = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var s = code.DefineLabel();

            code.Goto(s);
            code.MarkLabel(h);
            code.Pop();
            code.Aload0().Areturn();
            code.MarkLabel(b);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.InvokeStatic(Method("Lib", "make", "()Ljava/lang/Object;")).Astore0();
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(c);
            code.Aload0().Areturn();
            code.MarkLabel(s);
            code.Goto(b);
            method.Catch(b, c, h);
        }).Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "br L0",
            "L1:",
            "ldloc 0",
            "ret",
            "L2:",
            "try",
            "call Lib.work",
            "call Lib.make",
            "stloc 0",
            "call Lib.work",
            "leave L3",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L1",
            "end",
            "L3:",
            "ldloc 0",
            "ret",
            "L0:",
            "br L2");
    }

    /// <summary>
    /// The class of the exceptions can't be loaded. The runtime looks for it when an exception has been thrown.
    /// </summary>
    [TestMethod]
    public void ExceptionClassThatCannotBeLoaded()
    {
        Compile("()V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(start).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(end).Return();
            code.MarkLabel(handler).Pop().Return();
            tables.Catch(start, end, handler, "Lost");
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 2",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicMapException",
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
    /// The method pushes nothing: the catch handler drops its exception, and the fault handler doesn't load its own any more. .NET 8 and ikvmc
    /// would compute a stack size of 0, although the catch handler begins with the exception on the stack.
    /// </summary>
    [TestMethod]
    public void DroppedExceptionIsOnlyValueOnStack()
    {
        var method = Compile("()V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var catchHandler = code.DefineLabel();
            var next = code.DefineLabel();
            var nextEnd = code.DefineLabel();
            var faultHandler = code.DefineLabel();

            code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(end).Goto(next);
            code.MarkLabel(catchHandler).Pop();
            code.MarkLabel(next).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(nextEnd).InvokeStatic(Method("Lib", "close", "()V")).Return();
            code.MarkLabel(faultHandler).Astore0().InvokeStatic(Method("Lib", "close", "()V")).Aload0().Athrow();
            tables.Catch(start, end, catchHandler, "Failure");
            tables.Catch(next, nextEnd, faultHandler);
        });

        method.Cil.Should().ContainInOrder("catch Failure", "pop", "fault", "call Lib.close", "endfinally", "ret", "ldnull", "throw");
        method.Invoking(m => m.CreateDelegate<Action>()()).Should().NotThrow();
        Lib.Said.Should().Equal("work", "close");
    }

    /// <summary>
    /// The method loads an object, but its constructor hasn't been called yet, so there is nothing to push.
    /// </summary>
    [TestMethod]
    public void DroppedExceptionAfterLoadOfUninitializedObject()
    {
        var method = Compile("()V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(start).New(Class("Subject")).Astore0().Aload0().Pop();
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(end).Return();
            code.MarkLabel(handler).Pop().Return();
            tables.Catch(start, end, handler, "Failure");
        });

        method.Cil.Should().ContainInOrder("catch Failure", "pop", "ret", "ldnull", "throw");
        method.Invoking(m => m.CreateDelegate<Action>()()).Should().NotThrow();
    }

    /// <summary>
    /// The null is the only value that the Java code pushes, but it isn't written, because nobody needs it. So nothing else gives the stack a size.
    /// </summary>
    [TestMethod]
    public void DroppedExceptionAfterNullThatNobodyNeeds()
    {
        var method = Compile("()V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();
            var next = code.DefineLabel();

            code.AconstNull().Astore0();
            code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(end).Goto(next);
            code.MarkLabel(handler).Astore1();
            code.MarkLabel(next).Return();
            tables.Catch(start, end, handler, "Failure");
        });

        method.Cil.Should().ContainInOrder("catch Failure", "pop", "ret", "ldnull", "throw");
        method.Invoking(m => m.CreateDelegate<Action>()()).Should().NotThrow();
    }

}
