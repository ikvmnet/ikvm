using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Linking;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// The entries of the exception table (JVMS 4.7.3).
/// </summary>
[TestClass]
public class ExceptionTableTests : VerifierTestBase
{

    /// <summary>
    /// Verifies a method with an exception handler at 5. It has the instructions sipush at 0, pop at 3, return at 4, pop at 5 and return at 6.
    /// </summary>
    /// <param name="startOffset"></param>
    /// <param name="endOffset"></param>
    /// <param name="handlerOffset"></param>
    /// <param name="hasFrames">Whether the class file has stack map frames.</param>
    void VerifyEntry(int startOffset, int endOffset, int handlerOffset, bool hasFrames)
    {
        Version = hasFrames ? ClassFormatVersion.Java8 : ClassFormatVersion.Java5;
        Verify("()V", (code, tables) =>
        {
            code.Sipush(1).Pop().Return();
            if (hasFrames)
                tables.Frame([], "java/lang/Throwable");

            code.Pop().Return();
            tables.Catch(startOffset, endOffset, handlerOffset);
        });
    }

    /// <summary>
    /// The range can reach up to the end of the code, and can contain its own handler.
    /// </summary>
    [TestMethod]
    [DataRow(0, 4)]
    [DataRow(0, 7)]
    public void ProtectedRange(int startOffset, int endOffset)
    {
        VerifyEntry(startOffset, endOffset, 5, hasFrames: true);
        VerifyEntry(startOffset, endOffset, 5, hasFrames: false);
    }

    /// <summary>
    /// A class file can't be read at all if a range is empty, or if an entry lies outside of the code.
    /// </summary>
    [TestMethod]
    [DataRow(0, 0, 5)]
    [DataRow(3, 0, 5)]
    [DataRow(0, 8, 5)]
    [DataRow(0, 4, 7)]
    public void EntryOutsideOfCodeFails(int startOffset, int endOffset, int handlerOffset)
    {
        FluentActions.Invoking(() => VerifyEntry(startOffset, endOffset, handlerOffset, hasFrames: true)).Should().Throw<ClassFormatException>();
        FluentActions.Invoking(() => VerifyEntry(startOffset, endOffset, handlerOffset, hasFrames: false)).Should().Throw<ClassFormatException>();
    }

    /// <summary>
    /// An offset has to be that of an instruction. HotSpot throws a ClassFormatError for this one, although it only finds it while it verifies.
    /// </summary>
    [TestMethod]
    [DataRow(1, 4, 5, "Illegal exception table start_pc 1")]
    [DataRow(0, 2, 5, "Illegal exception table end_pc 2")]
    [DataRow(0, 4, 1, "Illegal exception table handler_pc 1")]
    public void OffsetInsideOfInstructionFails(int startOffset, int endOffset, int handlerOffset, string message)
    {
        FluentActions.Invoking(() => VerifyEntry(startOffset, endOffset, handlerOffset, hasFrames: true)).Should().Throw<MalformedAttributeException>().WithMessage(message + "*");
        FluentActions.Invoking(() => VerifyEntry(startOffset, endOffset, handlerOffset, hasFrames: false)).Should().Throw<MalformedAttributeException>().WithMessage(message + "*");
    }

    /// <summary>
    /// The method begins without an exception, so its first instruction can't be a handler. That is an error, too, if the protected instructions are never
    /// executed.
    /// </summary>
    [TestMethod]
    [DataRow(0, 4)]
    [DataRow(5, 7)]
    public void HandlerAtBeginningFails(int startOffset, int endOffset)
    {
        FluentActions.Invoking(() => VerifyEntry(startOffset, endOffset, 0, hasFrames: true)).Should().Throw<BytecodeVerificationException>();
        FluentActions.Invoking(() => VerifyEntry(startOffset, endOffset, 0, hasFrames: false)).Should().Throw<MalformedAttributeException>().WithMessage("Illegal exception table handler_pc 0*");
    }

    /// <summary>
    /// The exception needs a place on the operand stack, even if the protected instructions never throw.
    /// </summary>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void HandlerWithoutOperandStackFails(bool hasFrames)
    {
        Version = hasFrames ? ClassFormatVersion.Java8 : ClassFormatVersion.Java5;
        FluentActions.Invoking(() => Verify("()V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(start).Nop();
            code.MarkLabel(end).Return();
            if (hasFrames)
                tables.Frame([], "java/lang/Throwable");

            code.MarkLabel(handler).Goto(handler);
            tables.Catch(start, end, handler);
        }, maxStack: 0)).Should().Throw<BytecodeVerificationException>().WithMessage("Operand stack overflow (offset 2)");
    }

    /// <summary>
    /// Only a subclass of Throwable can be caught.
    /// </summary>
    [TestMethod]
    public void CatchTypeIsNoThrowable()
    {
        FluentActions.Invoking(() => VerifyCatchType("Box")).Should().Throw<BytecodeVerificationException>().WithMessage("Catch type is not a subclass of Throwable in exception handler (offset 2)");

        VerifyCatchType("Failure");
        VerifyCatchType("java/lang/Throwable");
    }

    /// <summary>
    /// Verifies a method that catches the exceptions of a class.
    /// </summary>
    /// <param name="className"></param>
    void VerifyCatchType(string className) => Verify("()V", (code, tables) =>
    {
        var start = code.DefineLabel();
        var end = code.DefineLabel();
        var handler = code.DefineLabel();

        code.MarkLabel(start).Nop();
        code.MarkLabel(end).Return();
        code.MarkLabel(handler).Pop().Return();
        tables.Catch(start, end, handler, className);
    });

    /// <summary>
    /// A return between two protected ranges isn't protected itself, so the local variables can have other types there than the handler
    /// expects. javac divides the ranges like this if the return is in a try block with finally.
    /// </summary>
    [TestMethod]
    public void ReturnBetweenRangesIsUnprotected()
    {
        Version = ClassFormatVersion.Java8;
        Verify("(Ljava/lang/Object;I)V", (code, tables) =>
        {
            var firstStart = code.DefineLabel();
            var firstEnd = code.DefineLabel();
            var secondStart = code.DefineLabel();
            var secondEnd = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(firstStart).InvokeStatic(Method("Lib", "work", "()V")).Iload1().Istore0();
            code.MarkLabel(firstEnd).Return();

            tables.Frame(["java/lang/Object", StackMapType.Int]);
            code.MarkLabel(secondStart).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(secondEnd).Return();

            tables.Frame(["java/lang/Object", StackMapType.Int], "java/lang/Throwable");
            code.MarkLabel(handler).Pop().Return();

            tables.Catch(firstStart, firstEnd, handler);
            tables.Catch(secondStart, secondEnd, handler);
        });
    }

}
