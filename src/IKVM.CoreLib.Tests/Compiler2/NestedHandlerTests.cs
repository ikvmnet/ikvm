using System;
using System.Linq;
using System.Threading;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Tests.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Handlers for finally whose try block is inside of another one. A fault handler is executed while the stack of the code that threw is still there. So a
/// handler that calls a method doesn't become one here, because the method can need any amount of the stack. The methods are executed as well.
/// </summary>
[TestClass]
public class NestedHandlerTests : CompilerTestBase
{

    /// <summary>
    /// Compiles <c>try { try { fail(); } finally { ... } } catch (Error e) { }</c>. What is thrown is a <see cref="Failure"/>, so it goes on to the caller.
    /// </summary>
    /// <param name="writeFinallyBlock">Writes what the finally block does. Local variable 0 is a <see cref="Subject"/>, 1 is a flag, and 2 is the
    /// exception.</param>
    /// <returns></returns>
    CompiledMethod CompileNested(Action<CodeBuilder, MethodTables> writeFinallyBlock) => Compile("(LSubject;Z)V", (code, tables) =>
    {
        var start = code.DefineLabel();
        var end = code.DefineLabel();
        var handler = code.DefineLabel();
        var outerHandler = code.DefineLabel();

        // only the test with a dynamic call site needs the frames, because its class file is one for Java 8
        code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
        code.MarkLabel(end).Return();
        code.MarkLabel(handler);
        tables.Frame(["Subject", StackMapType.Int], "java/lang/Throwable");
        code.Astore2();
        writeFinallyBlock(code, tables);
        code.Aload2().Athrow();
        code.MarkLabel(outerHandler);
        tables.Frame(["Subject", StackMapType.Int], "java/lang/Error");
        code.Pop().Return();
        tables.Catch(start, end, handler);
        tables.Catch(start, outerHandler, outerHandler, "java/lang/Error");
    });

    /// <summary>
    /// The same for a finally block that needs no exception table.
    /// </summary>
    /// <param name="writeFinallyBlock"></param>
    /// <returns></returns>
    CompiledMethod CompileNested(Action<CodeBuilder> writeFinallyBlock) => CompileNested((code, _) => writeFinallyBlock(code));

    /// <summary>
    /// Executes a method that throws a <see cref="Failure"/>.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="flag"></param>
    /// <returns>The object that the method has got.</returns>
    static Subject Execute(CompiledMethod method, bool flag = false)
    {
        var subject = new Subject();
        method.CreateDelegate<Action<Subject, bool>>().Invoking(m => m(subject, flag)).Should().Throw<Failure>();
        return subject;
    }

    /// <summary>
    /// The exception is caught and stored, and the handler of the Java code throws it again when it is finished.
    /// </summary>
    [TestMethod]
    public void HandlerWithCall()
    {
        var method = CompileNested(code => code.InvokeStatic(Method("Lib", "close", "()V")));

        method.Cil.Should().Equal(
            "try",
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
            "leave L2",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "call Lib.close",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "catch JavaError",
            "pop",
            "leave L3",
            "end",
            "L3:",
            "ret",
            "L2:",
            "ret");
        Execute(method);
        Lib.Said.Should().Equal("close");
    }

    /// <summary>
    /// The finally block only stores something in a field.
    /// </summary>
    [TestMethod]
    public void HandlerWithoutCall()
    {
        var method = CompileNested(code => code.Aload0().Iconst1().PutField(Field("Subject", "count", "I")));

        method.Cil.Should().Equal(
            "try",
            "try",
            "call Lib.fail",
            "leave L0",
            "fault",
            "ldarg 0",
            "ldc.i4 1",
            "stfld Subject.count",
            "endfinally",
            "end",
            "L0:",
            "leave L1",
            "catch JavaError",
            "pop",
            "leave L2",
            "end",
            "L2:",
            "ret",
            "L1:",
            "ret");
        Execute(method).count.Should().Be(1);
    }

    /// <summary>
    /// The call of a constructor and that of a dynamic call site count, too. Nothing else does.
    /// </summary>
    [TestMethod]
    public void WhatCountsAsCall()
    {
        Version = ClassFormatVersion.Java8;
        var handlers = new (Action<CodeBuilder> Write, bool IsCall)[]
        {
            (code => code.InvokeStatic(Method("Lib", "close", "()V")), true),
            (code => code.Aload0().InvokeVirtual(Method("Subject", "close", "()V")), true),
            (code => code.New(Class("Circle")).Dup().InvokeSpecial(Method("Circle", "<init>", "()V")).Pop(), true),
            (code => code.AconstNull().Checkcast(Class("Shape")).InvokeInterface(InterfaceMethod("Shape", "draw", "()V"), 1, 0), true),
            (code => code.InvokeDynamic(CallSite("work", "()V", StaticMethodHandle("Bootstrap", "plain", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;)Ljava/lang/invoke/CallSite;")), 0, 0), true),
            (code => code.GetStatic(Field("Subject", "total", "I")).Iconst1().Iadd().PutStatic(Field("Subject", "total", "I")), false),
            (code => code.Aload0().GetField(Field("Subject", "value", "Ljava/lang/Object;")).Checkcast(Class("Box")).Pop(), false),
            (code => code.Aload0().MonitorEnter().Aload0().MonitorExit(), false),
            (code => code.Bipush(6).Iload1().Idiv().Newarray((byte)ArrayComponentKind.Int).Arraylength().Pop(), false),
        };

        for (var i = 0; i < handlers.Length; i++)
            CompileNested(handlers[i].Write).Cil.Contains("fault").Should().Be(!handlers[i].IsCall, $"of handler {i}");
    }

    /// <summary>
    /// The finally block only calls something if the flag is set.
    /// </summary>
    [TestMethod]
    public void HandlerWithCallOnOneWay()
    {
        var method = CompileNested(code =>
        {
            var skip = code.DefineLabel();

            code.Iload1().Ifeq(skip);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.MarkLabel(skip).Nop();
        });

        method.Cil.Should().NotContain("fault");
        Execute(method, flag: false);
        Lib.Said.Should().BeEmpty();
        Execute(method, flag: true);
        Lib.Said.Should().Equal("close");
    }

    /// <summary>
    /// javac often lets the handler protect its first instruction, which stores the exception. That can't throw, but it has a try block of its own all the
    /// same: if a thread of .NET Framework is aborted while it is in the catch handler, the abort is raised at this instruction. Then the handler is executed
    /// again, so that the finally block isn't lost.
    /// </summary>
    /// <param name="isInSameEntry">Whether the entry of the exception table for the try block also covers the store. javac writes that if the try block
    /// always throws, because then nothing stands between it and the handler.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HandlerThatProtectsItsStore(bool isInSameEntry)
    {
        var method = Compile("(LSubject;Z)V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();
            var stored = code.DefineLabel();
            var outerHandler = code.DefineLabel();

            code.MarkLabel(start).New(Class("Failure")).Dup().InvokeSpecial(Method("Failure", "<init>", "()V")).Athrow();
            code.MarkLabel(end);
            if (!isInSameEntry)
                code.Return();

            code.MarkLabel(handler).Astore2();
            code.MarkLabel(stored).InvokeStatic(Method("Lib", "close", "()V")).Aload2().Athrow();
            code.MarkLabel(outerHandler).Pop().Return();
            tables.Catch(start, isInSameEntry ? stored : end, handler);
            if (!isInSameEntry)
                tables.Catch(handler, stored, handler);

            tables.Catch(start, outerHandler, outerHandler, "java/lang/Error");
        });

        method.Cil.Should().ContainInConsecutiveOrder("try", "ldloc 0", "stloc 1");
        method.Cil.Count(i => i == "catch Exception").Should().Be(2);
        Execute(method);
        Lib.Said.Should().Equal("close");
    }

    /// <summary>
    /// <c>synchronized (lock) { try { fail(); } finally { close(); } }</c> The outer try block is that of synchronized. Its handler only releases the lock,
    /// so it stays a finally handler.
    /// </summary>
    [TestMethod]
    public void SynchronizedAsOuterBlock()
    {
        var method = Compile("(Ljava/lang/Object;)V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();
            var release = code.DefineLabel();
            var released = code.DefineLabel();
            var releaseHandler = code.DefineLabel();
            var releaseHandlerEnd = code.DefineLabel();
            var exit = code.DefineLabel();

            code.Aload0().Dup().Astore1().MonitorEnter();
            code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(end).InvokeStatic(Method("Lib", "close", "()V")).Goto(release);
            code.MarkLabel(handler).Astore2().InvokeStatic(Method("Lib", "close", "()V")).Aload2().Athrow();
            code.MarkLabel(release).Aload1().MonitorExit();
            code.MarkLabel(released).Goto(exit);
            code.MarkLabel(releaseHandler).Astore3().Aload1().MonitorExit();
            code.MarkLabel(releaseHandlerEnd).Aload3().Athrow();
            code.MarkLabel(exit).Return();
            tables.Catch(start, end, handler);
            tables.Catch(start, released, releaseHandler);
            tables.Catch(releaseHandler, releaseHandlerEnd, releaseHandler);
        });

        method.Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "stloc 0",
            "call MonitorEnter",
            "try",
            "try",
            "call Lib.fail",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 1",
            "leave L1",
            "end",
            "L0:",
            "call Lib.close",
            "br L2",
            "L1:",
            "ldloc 1",
            "stloc 2",
            "call Lib.close",
            "ldloc 2",
            "call UnmapException",
            "throw",
            "L2:",
            "leave L3",
            "finally",
            "ldloc 0",
            "call MonitorExit",
            "endfinally",
            "end",
            "L3:",
            "ret");
        method.CreateDelegate<Action<object>>().Invoking(m => m(new())).Should().Throw<Failure>();
        Lib.Said.Should().Equal("lock", "close", "unlock");
    }

    /// <summary>
    /// The outer block contains two try statements with a finally block. Only the first of these calls something.
    /// </summary>
    [TestMethod]
    public void TwoHandlers()
    {
        var method = Compile("(LSubject;Z)V", (code, tables) =>
        {
            var firstStart = code.DefineLabel();
            var firstEnd = code.DefineLabel();
            var firstHandler = code.DefineLabel();
            var secondStart = code.DefineLabel();
            var secondEnd = code.DefineLabel();
            var secondHandler = code.DefineLabel();
            var outerHandler = code.DefineLabel();

            code.MarkLabel(firstStart).Iload1().InvokeStatic(Method("Lib", "failIf", "(Z)V"));
            code.MarkLabel(firstEnd).Goto(secondStart);
            code.MarkLabel(firstHandler).Astore2().InvokeStatic(Method("Lib", "close", "()V")).Aload2().Athrow();
            code.MarkLabel(secondStart).InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(secondEnd).Return();
            code.MarkLabel(secondHandler).Astore2().Aload0().Iconst1().PutField(Field("Subject", "count", "I")).Aload2().Athrow();
            code.MarkLabel(outerHandler).Pop().Return();
            tables.Catch(firstStart, firstEnd, firstHandler);
            tables.Catch(secondStart, secondEnd, secondHandler);
            tables.Catch(firstStart, outerHandler, outerHandler, "java/lang/Error");
        });

        method.Cil.Count(i => i == "fault").Should().Be(1);
        Execute(method, flag: true).count.Should().Be(0);
        Lib.Said.Should().Equal("close");
        Execute(method, flag: false).count.Should().Be(1);
        Lib.Said.Should().Equal("close");
    }

    /// <summary>
    /// Two parts of the code have the same handler, and between them stands a call without one. So there are two try blocks, and both lead to the handler.
    /// </summary>
    [TestMethod]
    public void HandlerOfTwoTryBlocks()
    {
        var method = Compile("(LSubject;Z)V", (code, tables) =>
        {
            var firstStart = code.DefineLabel();
            var firstEnd = code.DefineLabel();
            var secondStart = code.DefineLabel();
            var secondEnd = code.DefineLabel();
            var handler = code.DefineLabel();
            var outerHandler = code.DefineLabel();

            code.MarkLabel(firstStart).Iload1().InvokeStatic(Method("Lib", "failIf", "(Z)V"));
            code.MarkLabel(firstEnd).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(secondStart).InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(secondEnd).Return();
            code.MarkLabel(handler).Astore2().InvokeStatic(Method("Lib", "close", "()V")).Aload2().Athrow();
            code.MarkLabel(outerHandler).Pop().Return();
            tables.Catch(firstStart, firstEnd, handler);
            tables.Catch(secondStart, secondEnd, handler);
            tables.Catch(firstStart, outerHandler, outerHandler, "java/lang/Error");
        });

        method.Cil.Should().NotContain("fault");
        method.Cil.Count(i => i == "try").Should().Be(3);
        method.Cil.Count(i => i == "call Lib.close").Should().Be(1);
        Execute(method, flag: true);
        Lib.Said.Should().Equal("close");
        Lib.Said.Clear();
        Execute(method, flag: false);
        Lib.Said.Should().Equal("work", "close");
    }

    /// <summary>
    /// <c>finally { try { one(); } finally { subject.count = 1; } }</c> The outer finally block calls something and is ordinary code. The one in it needn't
    /// be.
    /// </summary>
    [TestMethod]
    public void HandlerInHandler()
    {
        var method = CompileNested((code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();
            var exit = code.DefineLabel();

            code.MarkLabel(start).InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(end).Aload0().Iconst1().PutField(Field("Subject", "count", "I")).Goto(exit);
            code.MarkLabel(handler).Astore3().Aload0().Iconst1().PutField(Field("Subject", "count", "I")).Aload3().Athrow();
            code.MarkLabel(exit);
            tables.Catch(start, end, handler);
        });

        method.Cil.Should().Equal(
            "try",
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
            "leave L2",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "try",
            "call Lib.one",
            "leave L3",
            "fault",
            "ldarg 0",
            "ldc.i4 1",
            "stfld Subject.count",
            "endfinally",
            "end",
            "L3:",
            "ldarg 0",
            "ldc.i4 1",
            "stfld Subject.count",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "catch JavaError",
            "pop",
            "leave L4",
            "end",
            "L4:",
            "ret",
            "L2:",
            "ret");
        Execute(method).count.Should().Be(1);
        Lib.Said.Should().Equal("one");
    }

    /// <summary>
    /// The finally block executes its own method again, which fails as well, and so on. HotSpot manages thousands of levels. So the stack of the code that
    /// threw has to be free when the block is executed. With a fault handler it would still be there, and every level would take 6 to 16 KB.
    /// </summary>
    [TestMethod]
    public unsafe void EveryLevelFails()
    {
        // the stack is large enough for a fault handler, because an overflow would end the process with all tests
        const int LevelCount = 1000, MaxLevelSize = 2048, StackSize = 64 * 1024 * 1024;

        var execute = CompileNested(code => code.InvokeStatic(Method("Lib", "callBack", "()V"))).CreateDelegate<Action<Subject, bool>>();
        var level = 0;
        long firstAddress = 0, lastAddress = 0;
        var thread = new Thread(
            () =>
            {
                Lib.OnCallBack = () =>
                {
                    // the address of a local variable shows how much of the stack is in use
                    var local = 0;
                    lastAddress = (long)&local;
                    if (level++ == 0)
                        firstAddress = lastAddress;

                    if (level < LevelCount)
                        execute(new Subject(), false);
                };

                try
                {
                    execute(new Subject(), false);
                }
                catch (Failure)
                {
                }
            },
            StackSize);
        thread.Start();
        thread.Join();

        level.Should().Be(LevelCount);
        ((firstAddress - lastAddress) / LevelCount).Should().BeLessThan(MaxLevelSize);
    }

    /// <summary>
    /// A .NET caller has an exception filter. It sees what the finally block has done. With a fault handler it would be executed before.
    /// </summary>
    [TestMethod]
    public void FilterOfCaller()
    {
        var execute = CompileNested(code => code.InvokeStatic(Method("Lib", "close", "()V"))).CreateDelegate<Action<Subject, bool>>();
        string[] saidBeforeFilter = [];

        try
        {
            execute(new Subject(), false);
        }
        catch (Failure) when (isCaught())
        {
        }

        saidBeforeFilter.Should().Equal("close");

        bool isCaught()
        {
            saidBeforeFilter = Lib.Said.ToArray();
            return true;
        }
    }

}
