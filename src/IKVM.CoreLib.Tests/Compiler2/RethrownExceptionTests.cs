using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

using FluentAssertions;

using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Tests.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// What an exception handler does with the exception before it throws it again. Only if nothing happens to the exception, the handler becomes a fault handler
/// of .NET, which doesn't get it. The methods are executed as well. Whatever the compiler decides, the right exception has to come out, and everything has
/// to happen in the right order.
/// </summary>
[TestClass]
public class RethrownExceptionTests : CompilerTestBase
{

    /// <summary>
    /// Compiles a method with a handler for the exception of Lib.fail, a <see cref="Failure"/>, and executes it twice.
    /// </summary>
    /// <param name="writeHandler">Writes the handler. When it begins, the exception is on the stack. Local variable 0 is a flag, 1 is another exception,
    /// a <see cref="JavaRuntimeException"/>, and 2 is free.</param>
    /// <param name="isFaultHandler">Whether a fault handler has to come out.</param>
    /// <param name="withoutFlag">What the method says if the flag is false, and the exception that it throws in the end.</param>
    /// <param name="withFlag">The same if the flag is true. If it is left out, the flag must not matter.</param>
    void Check(Action<CodeBuilder> writeHandler, bool isFaultHandler, string[] withoutFlag, string[]? withFlag = null)
    {
        CheckMethod(
            (code, method) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();

                code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
                code.MarkLabel(end).Return();
                code.MarkLabel(handler);
                writeHandler(code);
                method.Catch(start, end, handler);
            },
            isFaultHandler, withoutFlag, withFlag);
    }

    /// <summary>
    /// Compiles a method and executes it twice.
    /// </summary>
    /// <param name="writeCode">Writes the instructions and the exception table. Local variable 0 is a flag, 1 is an exception, a
    /// <see cref="JavaRuntimeException"/>, and the others are free.</param>
    /// <param name="isFaultHandler">Whether a fault handler has to come out.</param>
    /// <param name="withoutFlag">What the method says if the flag is false, and the exception that it throws in the end.</param>
    /// <param name="withFlag">The same if the flag is true. If it is left out, the flag must not matter.</param>
    void CheckMethod(Action<CodeBuilder, MethodTables> writeCode, bool isFaultHandler, string[] withoutFlag, string[]? withFlag = null)
    {
        var compiled = Compile("(ZLjava/lang/Throwable;)V", writeCode);
        compiled.Cil.Contains("fault").Should().Be(isFaultHandler);

        var execute = compiled.CreateDelegate<Action<bool, Exception>>();
        run(false).Should().Equal(withoutFlag);
        run(true).Should().Equal(withFlag ?? withoutFlag);

        List<string> run(bool flag)
        {
            Lib.Said.Clear();
            try
            {
                execute(flag, new JavaRuntimeException("other"));
                Lib.Said.Add("nothing thrown");
            }
            catch (Exception e)
            {
                Lib.Said.Add(e.GetType().Name);
            }

            return Lib.Said.ToList();
        }
    }

    #region On the operand stack

    /// <summary>
    /// The handler computes something above the exception.
    /// </summary>
    [TestMethod]
    public void ComputesAboveIt()
    {
        Check(
            code => code.Iconst1().Iconst2().Iadd().Dup().InvokeStatic(Method("Lib", "use", "(II)V")).Athrow(),
            isFaultHandler: true,
            ["3 3", nameof(Failure)]);
    }

    /// <summary>
    /// The handler changes the order of other values above the exception.
    /// </summary>
    [TestMethod]
    public void RearrangesValuesAboveIt()
    {
        Check(
            code => code.Iconst1().Iconst2().Swap().DupX1().InvokeStatic(Method("Lib", "use", "(III)V")).Athrow(),
            isFaultHandler: true,
            ["1 2 1", nameof(Failure)]);
    }

    /// <summary>
    /// The handler creates an object above the exception. Until its constructor is called, .NET knows nothing about it.
    /// </summary>
    [TestMethod]
    public void CreatesObjectAboveIt()
    {
        Check(
            code => code.New(Class("Box")).Dup().InvokeSpecial(Method("Box", "<init>", "()V")).InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V")).Athrow(),
            isFaultHandler: true,
            [nameof(Box), nameof(Failure)]);
    }

    /// <summary>
    /// The handler does nothing at all but throw the exception again.
    /// </summary>
    [TestMethod]
    public void OnlyThrowsIt()
    {
        Check(
            code => code.Athrow(),
            isFaultHandler: true,
            [nameof(Failure)]);
    }

    /// <summary>
    /// The handler is in the range of another one that leaves the exception on the stack, too.
    /// </summary>
    [TestMethod]
    public void HandlerInRangeOfAnother()
    {
        CheckMethod(
            (code, method) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var inner = code.DefineLabel();
                var outer = code.DefineLabel();

                code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
                code.MarkLabel(end).Return();
                code.MarkLabel(inner).InvokeStatic(Method("Lib", "one", "()V")).Athrow();
                code.MarkLabel(outer).InvokeStatic(Method("Lib", "two", "()V")).Athrow();
                method.Catch(start, end, inner);
                method.Catch(start, outer, outer);
            },
            isFaultHandler: true,
            ["one", "two", nameof(Failure)]);
    }

    /// <summary>
    /// The handler is in a synchronized block, as Eclipse's compiler writes it. The lock is released once, after the handler. If the handler calls a method,
    /// it doesn't become a fault handler (see <see cref="NestedHandlerTests"/>).
    /// </summary>
    /// <param name="callsMethod">Whether the handler calls a method, or stores something in a field.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HandlerInSynchronizedBlock(bool callsMethod)
    {
        Subject.total = 0;
        CheckMethod(
            (code, method) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();
                var release = code.DefineLabel();
                var released = code.DefineLabel();

                code.Aload1().Dup().Astore2().MonitorEnter();
                code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
                code.MarkLabel(end).Aload2().MonitorExit().Return();
                code.MarkLabel(handler);
                if (callsMethod)
                    code.InvokeStatic(Method("Lib", "close", "()V"));
                else
                    code.Iconst1().PutStatic(Field("Subject", "total", "I"));

                code.Athrow();
                code.MarkLabel(release).Aload2().MonitorExit();
                code.MarkLabel(released).Athrow();
                method.Catch(start, end, handler);
                method.Catch(start, released, release);
            },
            isFaultHandler: !callsMethod,
            callsMethod ? ["lock", "close", "unlock", nameof(Failure)] : ["lock", "unlock", nameof(Failure)]);
        Subject.total.Should().Be(callsMethod ? 0 : 1);
    }

    /// <summary>
    /// There is a value on the stack when the try block begins. Afterwards it is there again, but in the handler it isn't.
    /// </summary>
    [TestMethod]
    public void ValueBelowTryBlock()
    {
        CheckMethod(
            (code, method) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();

                code.Iconst5();
                code.MarkLabel(start).Iload0().InvokeStatic(Method("Lib", "failIf", "(Z)V"));
                code.MarkLabel(end).InvokeStatic(Method("Lib", "use", "(I)V")).Return();
                code.MarkLabel(handler).InvokeStatic(Method("Lib", "close", "()V")).Athrow();
                method.Catch(start, end, handler);
            },
            isFaultHandler: true,
            ["5", "nothing thrown"],
            ["close", nameof(Failure)]);
    }

    /// <summary>
    /// Another exception is thrown while the handler is executed. It takes the place of the first one.
    /// </summary>
    [TestMethod]
    public void HandlerFails()
    {
        Check(
            code => code.InvokeStatic(Method("Lib", "close", "()V")).InvokeStatic(Method("Lib", "failOtherwise", "()V")).Athrow(),
            isFaultHandler: true,
            ["close", nameof(JavaRuntimeException)]);
    }

    /// <summary>
    /// The handler gives a copy of the exception to a method.
    /// </summary>
    [TestMethod]
    public void LogsCopy()
    {
        Check(
            code => code.Dup().InvokeStatic(Method("Lib", "log", "(Ljava/lang/Throwable;)V")).Athrow(),
            isFaultHandler: false,
            [nameof(Failure), nameof(Failure)]);
    }

    /// <summary>
    /// The handler casts the exception.
    /// </summary>
    [TestMethod]
    public void CastsIt()
    {
        Check(
            code => code.Checkcast(Class("java/lang/Throwable")).Athrow(),
            isFaultHandler: false,
            [nameof(Failure)]);
    }

    /// <summary>
    /// The exception changes places with another value, and back again.
    /// </summary>
    [TestMethod]
    public void SwapsIt()
    {
        Check(
            code => code.Iconst1().Swap().Swap().InvokeStatic(Method("Lib", "use", "(I)V")).Athrow(),
            isFaultHandler: false,
            ["1", nameof(Failure)]);
    }

    /// <summary>
    /// The exception is stored in a local variable, but not at the beginning of the handler.
    /// </summary>
    [TestMethod]
    public void StoresItLater()
    {
        Check(
            code => code.InvokeStatic(Method("Lib", "one", "()V")).Astore2().InvokeStatic(Method("Lib", "two", "()V")).Aload2().Athrow(),
            isFaultHandler: false,
            ["one", "two", nameof(Failure)]);
    }

    /// <summary>
    /// The handler drops the exception and throws another one.
    /// </summary>
    [TestMethod]
    public void DropsItAndThrowsOther()
    {
        Check(
            code => code.Pop().Aload1().Athrow(),
            isFaultHandler: false,
            [nameof(JavaRuntimeException)]);
    }

    /// <summary>
    /// The handler throws another exception while the first one is still on the stack.
    /// </summary>
    [TestMethod]
    public void ThrowsOtherAboveIt()
    {
        Check(
            code => code.Aload1().Athrow(),
            isFaultHandler: false,
            [nameof(JavaRuntimeException)]);
    }

    /// <summary>
    /// The handler branches while the exception is on the stack.
    /// </summary>
    [TestMethod]
    public void BranchesWithItOnStack()
    {
        Check(
            code =>
            {
                var end = code.DefineLabel();
                code.Iload0().Ifeq(end);
                code.InvokeStatic(Method("Lib", "close", "()V"));
                code.MarkLabel(end).Athrow();
            },
            isFaultHandler: false,
            [nameof(Failure)],
            ["close", nameof(Failure)]);
    }

    /// <summary>
    /// If the flag is set, the handler uses the exception and throws another one. Otherwise it throws the same one again.
    /// </summary>
    [TestMethod]
    public void UsesItOnOneWay()
    {
        Check(
            code =>
            {
                var again = code.DefineLabel();
                code.Iload0().Ifeq(again);
                code.InvokeStatic(Method("Lib", "log", "(Ljava/lang/Throwable;)V")).Aload1().Athrow();
                code.MarkLabel(again).Athrow();
            },
            isFaultHandler: false,
            [nameof(Failure)],
            [nameof(Failure), nameof(JavaRuntimeException)]);
    }

    #endregion

    #region In a local variable

    /// <summary>
    /// The handler loads the exception a second time, for something else than athrow.
    /// </summary>
    [TestMethod]
    public void LogsIt()
    {
        Check(
            code => code.Astore2().Aload2().InvokeStatic(Method("Lib", "log", "(Ljava/lang/Throwable;)V")).Aload2().Athrow(),
            isFaultHandler: false,
            [nameof(Failure), nameof(Failure)]);
    }

    /// <summary>
    /// If the flag is set, another exception is stored in the same local variable.
    /// </summary>
    [TestMethod]
    public void ReplacesItOnOneWay()
    {
        Check(
            code =>
            {
                var again = code.DefineLabel();
                code.Astore2().Iload0().Ifeq(again);
                code.Aload1().Astore2();
                code.MarkLabel(again).Aload2().Athrow();
            },
            isFaultHandler: false,
            [nameof(Failure)],
            [nameof(JavaRuntimeException)]);
    }

    /// <summary>
    /// What Java compilers write for <c>throw flag ? other : e</c>: both ways lead to the same athrow.
    /// </summary>
    [TestMethod]
    public void ChoosesWhatToThrow()
    {
        Check(
            code =>
            {
                var again = code.DefineLabel();
                var end = code.DefineLabel();
                code.Astore2().Iload0().Ifeq(again);
                code.Aload1().Goto(end);
                code.MarkLabel(again).Aload2();
                code.MarkLabel(end).Athrow();
            },
            isFaultHandler: false,
            [nameof(Failure)],
            [nameof(JavaRuntimeException)]);
    }

    /// <summary>
    /// If the flag is set, the handler returns.
    /// </summary>
    [TestMethod]
    public void ReturnsOnOneWay()
    {
        Check(
            code =>
            {
                var again = code.DefineLabel();
                code.Astore2().Iload0().Ifeq(again);
                code.Return();
                code.MarkLabel(again).Aload2().Athrow();
            },
            isFaultHandler: false,
            [nameof(Failure)],
            ["nothing thrown"]);
    }

    /// <summary>
    /// The handler throws the exception again at two places.
    /// </summary>
    [TestMethod]
    public void ThrowsItInTwoPlaces()
    {
        Check(
            code =>
            {
                var more = code.DefineLabel();
                code.Astore2().Iload0().Ifne(more);
                code.Aload2().Athrow();
                code.MarkLabel(more).InvokeStatic(Method("Lib", "close", "()V")).Aload2().Athrow();
            },
            isFaultHandler: true,
            [nameof(Failure)],
            ["close", nameof(Failure)]);
    }

    /// <summary>
    /// If the flag is set, the handler throws the exception in a try block of its own, but the load before the athrow isn't in it. The handler of this try
    /// block has to get the exception.
    /// </summary>
    [TestMethod]
    public void OnlyAthrowIsProtected()
    {
        CheckMethod(
            (code, method) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();
                var athrow = code.DefineLabel();
                var inner = code.DefineLabel();
                var last = code.DefineLabel();

                code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
                code.MarkLabel(end).Return();
                code.MarkLabel(handler).Astore2().Iload0().Ifeq(last).Aload2();
                code.MarkLabel(athrow).Athrow();
                code.MarkLabel(inner).InvokeStatic(Method("Lib", "log", "(Ljava/lang/Throwable;)V"));
                code.MarkLabel(last).Aload2().Athrow();
                method.Catch(start, end, handler);
                method.Catch(athrow, inner, inner);
            },
            isFaultHandler: false,
            [nameof(Failure)],
            [nameof(Failure), nameof(Failure)]);
    }

    /// <summary>
    /// If the flag is set, the handler loads the exception in a try block of its own, but the athrow after it isn't in it.
    /// </summary>
    [TestMethod]
    public void OnlyLoadIsProtected()
    {
        CheckMethod(
            (code, method) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();
                var innerStart = code.DefineLabel();
                var innerEnd = code.DefineLabel();
                var inner = code.DefineLabel();
                var last = code.DefineLabel();

                code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
                code.MarkLabel(end).Return();
                code.MarkLabel(handler).Astore2();
                code.MarkLabel(innerStart).InvokeStatic(Method("Lib", "close", "()V")).Iload0().Ifeq(last).Aload2();
                code.MarkLabel(innerEnd).Athrow();
                code.MarkLabel(inner).Pop();
                code.MarkLabel(last).Aload2().Athrow();
                method.Catch(start, end, handler);
                method.Catch(innerStart, innerEnd, inner);
            },
            isFaultHandler: false,
            ["close", nameof(Failure)]);
    }

    /// <summary>
    /// The handler contains a try block, whose own handler is only the athrow at the end. So the athrow can also throw another exception than the one in the
    /// local variable.
    /// </summary>
    [TestMethod]
    public void AthrowIsHandlerItself()
    {
        CheckMethod(
            (code, method) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();
                var innerStart = code.DefineLabel();
                var innerEnd = code.DefineLabel();
                var athrow = code.DefineLabel();

                code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
                code.MarkLabel(end).Return();
                code.MarkLabel(handler).Astore2();
                code.MarkLabel(innerStart).InvokeStatic(Method("Lib", "failOtherwise", "()V"));
                code.MarkLabel(innerEnd).Aload2();
                code.MarkLabel(athrow).Athrow();
                method.Catch(start, end, handler);
                method.Catch(innerStart, innerEnd, athrow);
            },
            isFaultHandler: false,
            [nameof(JavaRuntimeException)]);
    }

    #endregion

    #region Executed more than once

    /// <summary>
    /// The handler protects its own monitorexit. The first time that fails, because there is no lock in the local variable yet. Then the handler is executed
    /// again, and everything in it happens a second time.
    /// </summary>
    /// <param name="isStored">Whether the handler stores the exception in a local variable, or leaves it on the stack.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HandlerOfItsOwnMonitorexit(bool isStored)
    {
        CheckMethod(
            (code, method) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();
                var release = code.DefineLabel();
                var released = code.DefineLabel();

                code.Aload1().MonitorEnter().AconstNull().Astore2();
                code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
                code.MarkLabel(end).Return();
                code.MarkLabel(handler);
                if (isStored)
                    code.Astore3();

                code.InvokeStatic(Method("Lib", "close", "()V"));
                code.MarkLabel(release).Aload2().Aload1().Astore2().MonitorExit();
                code.MarkLabel(released);
                if (isStored)
                    code.Aload3();

                code.Athrow();
                method.Catch(start, end, handler);
                method.Catch(release, released, handler);
            },
            isFaultHandler: false,
            ["lock", "close", "close", "unlock", nameof(ArgumentNullException)]);
    }

    /// <summary>
    /// The handler releases two locks and only protects the second release. That always fails, so the handler is executed until the first release fails, too.
    /// </summary>
    [TestMethod]
    public void HandlerOfItsSecondMonitorexit()
    {
        CheckMethod(
            (code, method) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();
                var release = code.DefineLabel();
                var released = code.DefineLabel();

                code.Aload1().MonitorEnter().Aload1().MonitorEnter().AconstNull().Astore2();
                code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V"));
                code.MarkLabel(end).Return();
                code.MarkLabel(handler).Aload1().MonitorExit();
                code.MarkLabel(release).Aload2().MonitorExit();
                code.MarkLabel(released).Athrow();
                method.Catch(start, end, handler);
                method.Catch(release, released, handler);
            },
            isFaultHandler: false,
            ["lock", "lock", "unlock", "unlock", nameof(SynchronizationLockException)]);
    }

    #endregion

}
