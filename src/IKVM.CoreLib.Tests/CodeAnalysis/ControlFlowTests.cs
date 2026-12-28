using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Where the code of a method can lead (JVMS 4.9).
/// </summary>
[TestClass]
public class ControlFlowTests : VerifierTestBase
{

    /// <summary>
    /// At the end of the loop the object is of another class, and the code at its beginning needs a string.
    /// </summary>
    [TestMethod]
    public void LoopThatGeneralizesTypeFails()
    {
        FluentActions.Invoking(() => Verify("(ILjava/lang/String;Ljava/lang/Object;)V", code =>
        {
            var r = code.DefineLabel();
            var q = code.DefineLabel();
            var s = code.DefineLabel();

            code.Goto(s);
            code.MarkLabel(r);
            code.Aload1().InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.Return();
            code.MarkLabel(q);
            code.Iload0().Ifeq(r);
            code.Aload2().Astore1();
            code.Iinc(0, -1);
            code.MarkLabel(s);
            code.Goto(q);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected java.lang.String, found java.lang.Object (offset 4)");
    }

    /// <summary>
    /// The last block ends without a branch or a return.
    /// </summary>
    [TestMethod]
    public void FallingOffLastBlockFails()
    {
        FluentActions.Invoking(() => Verify("(I)V", code =>
        {
            var q = code.DefineLabel();
            var s = code.DefineLabel();
            var t = code.DefineLabel();

            code.Goto(s);
            code.MarkLabel(q);
            code.Goto(t);
            code.MarkLabel(s);
            code.Goto(q);
            code.MarkLabel(t);
            code.Nop();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Control flow falls through code end (offset 10)");
    }

    /// <summary>
    /// The target of a branch lies after the end of the code.
    /// </summary>
    [TestMethod]
    public void BranchPastEndOfCodeFails()
    {
        FluentActions.Invoking(() => Verify("(I)V", code =>
        {
            var e = code.DefineLabel();

            code.Iload0().Ifeq(e);
            code.Return();
            code.MarkLabel(e);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Illegal target of jump or branch (offset 5)");
    }

    /// <summary>
    /// The end of the code is no instruction.
    /// </summary>
    [TestMethod]
    public void BranchToEndOfCodeFails()
    {
        FluentActions.Invoking(() => Verify("()V", code =>
        {
            var s = code.DefineLabel();
            var end = code.DefineLabel();

            code.Jsr(s);
            code.Goto(end);
            code.MarkLabel(s);
            code.Astore0();
            code.Ret(0);
            code.MarkLabel(end);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Illegal target of jump or branch (offset 9)");
    }

    /// <summary>
    /// The last instruction isn't a branch or a return.
    /// </summary>
    [TestMethod]
    public void FallingOffEndOfCodeFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", code => code.Nop())).Should().Throw<BytecodeVerificationException>().WithMessage("Control flow falls through code end (offset 1)");
    }

    /// <summary>
    /// The keys of a lookupswitch have to be in ascending order.
    /// </summary>
    [TestMethod]
    public void SwitchWithDuplicateKeyFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload0().LookupSwitch(a, [(1, a), (1, b)]);
            code.MarkLabel(a);
            method.Frame([StackMapType.Int]);
            code.Return();
            code.MarkLabel(b);
            method.Frame([StackMapType.Int]);
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad lookupswitch instruction, the keys are not sorted (offset 1)");
    }

    /// <summary>
    /// An exception handler falls off the end of the code.
    /// </summary>
    [TestMethod]
    public void HandlerWithoutEndFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            method.Frame([], "java/lang/Throwable");
            code.Astore0();
            code.Aload0();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Control flow falls through code end (offset 6)");
    }

    /// <summary>
    /// An instruction between two entries of the exception table isn't protected, but the one after it is.
    /// </summary>
    [TestMethod]
    public void GapBetweenRangesIsUnprotected()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(Ljava/lang/Object;I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Iload1().Istore0();
            code.MarkLabel(b);
            code.Iload1();
            code.MarkLabel(c);
            code.Pop();
            code.MarkLabel(d);
            code.Return();
            code.MarkLabel(h);
            method.Frame(["java/lang/Object", StackMapType.Int], "java/lang/Throwable");
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
            method.Catch(c, d, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 8: int is not assignable to java.lang.Object (offset 6)");
    }

}
