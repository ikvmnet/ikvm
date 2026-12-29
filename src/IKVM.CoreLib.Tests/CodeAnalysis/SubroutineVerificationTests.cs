using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Subroutines, which only class files up to Java 6 can have (jsr and ret).
/// </summary>
[TestClass]
public class SubroutineVerificationTests : VerifierTestBase
{

    /// <summary>
    /// A subroutine can't call itself.
    /// </summary>
    [TestMethod]
    public void RecursionFails()
    {
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "m", "(I)V", (code, _) =>
        {
            var a = code.DefineLabel();
            var back = code.DefineLabel();

            code.Jsr(a);
            code.Return();
            code.MarkLabel(a);
            code.Astore2();
            code.Iload1().Ifeq(back);
            code.Jsr(a);
            code.MarkLabel(back);
            code.Ret(2);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 4: both returnAddress and returnAddress on the operand stack (offset 9)");
    }

    /// <summary>
    /// A subroutine is called with different depths of the operand stack.
    /// </summary>
    [TestMethod]
    public void DifferentStackDepthsFail()
    {
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "m", "()V", (code, _) =>
        {
            var a = code.DefineLabel();

            code.Jsr(a);
            code.Iconst0().Jsr(a);
            code.Pop();
            code.Return();
            code.MarkLabel(a);
            code.Astore1();
            code.Ret(1);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stack height 1 != 0 (offset 4)");
    }

    /// <summary>
    /// A subroutine falls off the end of the code.
    /// </summary>
    [TestMethod]
    public void FallingOffEndOfSubroutineFails()
    {
        FluentActions.Invoking(() => Verify("(I)V", code =>
        {
            var s = code.DefineLabel();
            var x = code.DefineLabel();

            code.Jsr(s);
            code.Return();
            code.MarkLabel(s);
            code.Astore1();
            code.Iload0().Ifeq(x);
            code.Ret(1);
            code.MarkLabel(x);
            code.Nop();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Control flow falls through code end (offset 12)");
    }

    /// <summary>
    /// A subroutine would return to the end of the code.
    /// </summary>
    [TestMethod]
    public void ReturnToEndOfCodeFails()
    {
        FluentActions.Invoking(() => Verify("()V", code =>
        {
            var s = code.DefineLabel();
            var c = code.DefineLabel();

            code.Goto(c);
            code.MarkLabel(s);
            code.Astore1();
            code.Ret(1);
            code.MarkLabel(c);
            code.Jsr(s);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Control flow falls through code end (offset 9)");
    }

    /// <summary>
    /// ret needs the address that jsr has pushed.
    /// </summary>
    [TestMethod]
    public void ReturnWithoutAddressFails()
    {
        FluentActions.Invoking(() => Verify("(I)V", code => code.Ret(0))).Should().Throw<BytecodeVerificationException>().WithMessage("Bad local variable type: expected a return address in local variable 0, found int (offset 0)");
    }

    /// <summary>
    /// Every call of a subroutine has a copy of its exception table entries, too.
    /// </summary>
    [TestMethod]
    public void TooManyExceptionHandlersInCopiesFail()
    {
        const int CallCount = 1100, HandlerCount = 1000;

        FluentActions.Invoking(() => Verify("()V", (code, tables) =>
        {
            var subroutine = code.DefineLabel();
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            for (var i = 0; i < CallCount; i++)
                code.Jsr(subroutine);

            code.Return();
            code.MarkLabel(subroutine).Astore0();
            code.MarkLabel(start).Nop();
            code.MarkLabel(end).Ret(0);
            code.MarkLabel(handler).Pop().Return();
            for (var i = 0; i < HandlerCount; i++)
                tables.Catch(start, end, handler);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Too many exception handlers in copies of subroutines*");
    }

    /// <summary>
    /// Each handler can return from the subroutine, and protects all of its instructions. To find out which of them can lead to a ret, each one
    /// would have to be looked at once for every handler.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    public void TooManyExceptionHandlersInSubroutineFail()
    {
        const int InstructionCount = 40000, HandlerCount = 2000;

        FluentActions.Invoking(() => Verify("()V", (code, tables) =>
        {
            var subroutine = code.DefineLabel();
            var start = code.DefineLabel();
            var end = code.DefineLabel();

            code.Jsr(subroutine).Return();
            code.MarkLabel(subroutine).Astore0();
            code.MarkLabel(start);
            for (var i = 0; i < InstructionCount; i++)
                code.Nop();

            code.MarkLabel(end).Ret(0);
            for (var i = 0; i < HandlerCount; i++)
            {
                var handler = code.DefineLabel();
                code.MarkLabel(handler).Pop().Ret(0);
                tables.Catch(start, end, handler);
            }
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Too many exception handlers in a method with subroutines*");
    }

    /// <summary>
    /// Every subroutine calls the next one twice, and the last one has a large switch. There are few instructions, but every copy has all cases.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    public void TooManySwitchCasesInCopiesFail()
    {
        const int SubroutineCount = 13, CaseCount = 4096;

        FluentActions.Invoking(() => Verify("(I)V", code =>
        {
            var subroutines = Enumerable.Range(0, SubroutineCount).Select(_ => code.DefineLabel()).ToArray();
            var end = code.DefineLabel();

            code.Jsr(subroutines[0]).Return();
            for (var i = 0; i < SubroutineCount - 1; i++)
                code.MarkLabel(subroutines[i]).Astore((ushort)(i + 1)).Jsr(subroutines[i + 1]).Jsr(subroutines[i + 1]).Ret((ushort)(i + 1));

            code.MarkLabel(subroutines[SubroutineCount - 1]).Astore(SubroutineCount).Iload0();
            code.TableSwitch(end, 0, Enumerable.Repeat(end, CaseCount).ToArray());
            code.MarkLabel(end).Ret(SubroutineCount);
        }, maxLocals: SubroutineCount + 1)).Should().Throw<BytecodeVerificationException>().WithMessage("Too many switch cases in copies of subroutines*");
    }

    /// <summary>
    /// Each handler can only be reached through the one before it, and the exception table has them in reverse order. So a search for the instructions
    /// that can be executed finds one handler each time it goes over the table, and there is a search for each subroutine.
    /// </summary>
    /// <param name="protectsAll">Whether an entry protects everything from the handler before its own on, or only that one handler.</param>
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    [Timeout(20000)]
    public void TooManyExceptionHandlersThatLeadToEachOtherFail(bool protectsAll)
    {
        const int SubroutineCount = 100, HandlerCount = 4000;

        FluentActions.Invoking(() => Verify("()V", (code, tables) =>
        {
            var subroutines = Enumerable.Range(0, SubroutineCount).Select(_ => code.DefineLabel()).ToArray();
            var handlers = Enumerable.Range(0, HandlerCount + 1).Select(_ => code.DefineLabel()).ToArray();

            code.MarkLabel(handlers[0]);
            foreach (var subroutine in subroutines)
                code.Jsr(subroutine);

            code.Return();
            foreach (var subroutine in subroutines)
                code.MarkLabel(subroutine).Astore0().Ret(0);

            for (var i = 1; i <= HandlerCount; i++)
                code.MarkLabel(handlers[i]).Athrow();

            var end = code.DefineLabel();
            code.MarkLabel(end);
            for (var i = HandlerCount; i > 0; i--)
                tables.Catch(handlers[i - 1], protectsAll ? end : handlers[i], handlers[i]);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Too many exception handlers that lead to each other");
    }

    /// <summary>
    /// What the Eclipse compiler writes for 1,200 try statements with a finally block, one after the other, if it compiles for Java 1.4. The limits are only
    /// there for class files that no compiler has written, so they must not refuse this one.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    public void ManyFinallyBlocks()
    {
        const int Count = 1200;

        FluentActions.Invoking(() => Verify("()V", (code, tables) =>
        {
            for (var i = 0; i < Count; i++)
            {
                var start = code.DefineLabel();
                var handler = code.DefineLabel();
                var subroutine = code.DefineLabel();
                var next = code.DefineLabel();
                var end = code.DefineLabel();

                code.MarkLabel(start).Nop().Goto(next);
                code.MarkLabel(handler).Astore1().Jsr(subroutine).Aload1().Athrow();
                code.MarkLabel(subroutine).Astore0().Nop().Ret(0);
                code.MarkLabel(next).Jsr(subroutine).MarkLabel(end);
                tables.Catch(start, handler, handler);
                tables.Catch(next, end, handler);
            }

            code.Return();
        }, maxLocals: 2)).Should().NotThrow();
    }

}
