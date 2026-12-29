using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;
using IKVM.CoreLib.Tests.Compiler2;
using IKVM.CoreLib.Tests.Linking;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// The kinds of stack map frames, and StackMapTable attributes that can't be read (JVMS 4.7.4).
/// </summary>
[TestClass]
public class StackMapTableFormatTests : VerifierTestBase
{

    /// <summary>
    /// The byte for an int in a frame.
    /// </summary>
    const byte IntegerTag = (byte)VerificationTypeInfoKind.Integer;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public StackMapTableFormatTests()
    {
        Version = ClassFormatVersion.Java8;
    }

    /// <summary>
    /// Verifies a method that has an ifeq at 1 which leads to 4, where it returns.
    /// </summary>
    /// <param name="stackMapTable">The content of the attribute.</param>
    /// <param name="maxLocals"></param>
    /// <param name="maxStack"></param>
    /// <param name="descriptor"></param>
    /// <param name="loadedLocal">A local variable that is loaded as an int before the method returns, or <c>null</c> for none.</param>
    /// <returns></returns>
    MethodAnalysis<TestJavaType> VerifyFrames(byte[] stackMapTable, int maxLocals = 2, int maxStack = TestMethodDefinition.DefaultSize, string descriptor = "(II)V", int? loadedLocal = null) => Verify(descriptor, (code, tables) =>
    {
        var target = code.DefineLabel();

        code.Iload0().Ifeq(target);
        code.MarkLabel(target);
        if (loadedLocal is { } index)
            code.Iload((ushort)index).Pop();

        code.Return();
        tables.StackMapTable = stackMapTable;
    }, maxStack, maxLocals);

    /// <summary>
    /// Finds the local variables that are ints according to the frame at 4: those that can be loaded as one there.
    /// </summary>
    /// <param name="stackMapTable"></param>
    /// <param name="maxLocals"></param>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    int[] GetInts(byte[] stackMapTable, int maxLocals = 2, string descriptor = "(II)V")
    {
        return Enumerable.Range(0, maxLocals).Where(isInt).ToArray();

        bool isInt(int index)
        {
            try
            {
                VerifyFrames(stackMapTable, maxLocals, descriptor: descriptor, loadedLocal: index);
                return true;
            }
            catch (BytecodeVerificationException e) when (e.Message.StartsWith("Bad local variable type"))
            {
                return false;
            }
        }
    }

    /// <summary>
    /// The frame has the same local variables as the beginning of the method, which consist of the parameters.
    /// </summary>
    [TestMethod]
    public void SameFrame()
    {
        GetInts([0, 1, 4]).Should().Equal(0, 1);
        GetInts([0, 1, StackMapTable.SameFrameExtended, 0, 4]).Should().Equal(0, 1);
    }

    /// <summary>
    /// The frame has fewer local variables.
    /// </summary>
    [TestMethod]
    public void ChopFrame()
    {
        GetInts([0, 1, StackMapTable.LastChopFrame, 0, 4]).Should().Equal(0);
        GetInts([0, 1, StackMapTable.LastChopFrame - 1, 0, 4]).Should().BeEmpty();
    }

    /// <summary>
    /// The frame has more local variables, whose types it contains.
    /// </summary>
    [TestMethod]
    public void AppendFrame()
    {
        GetInts([0, 1, StackMapTable.SameFrameExtended + 1, 0, 4, (byte)VerificationTypeInfoKind.Top], maxLocals: 3).Should().Equal(0, 1);

        // the third one only gets a value on one of the two ways, so the frame is wrong
        FluentActions.Invoking(() => VerifyFrames([0, 1, StackMapTable.SameFrameExtended + 1, 0, 4, IntegerTag], maxLocals: 3)).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames*");
    }

    /// <summary>
    /// The frame contains all types.
    /// </summary>
    [TestMethod]
    public void FullFrame()
    {
        GetInts([0, 1, StackMapTable.FullFrame, 0, 4, 0, 1, IntegerTag, 0, 0]).Should().Equal(0);
    }

    /// <summary>
    /// The frame has the same local variables and one value on the operand stack.
    /// </summary>
    [TestMethod]
    public void SameLocalsOneStackItemFrame()
    {
        foreach (var stackMapTable in new byte[][]
        {
            [0, 1, StackMapTable.FirstSameLocalsOneStackItemFrame + 4, IntegerTag],
            [0, 1, StackMapTable.SameLocalsOneStackItemFrameExtended, 0, 4, IntegerTag],
        })
        {
            var analysis = Verify("()V", (code, tables) =>
            {
                var target = code.DefineLabel();

                code.Iconst1().Goto(target);
                code.MarkLabel(target).Pop().Return();
                tables.StackMapTable = stackMapTable;
            });
            analysis.GetMergePoint(2).StackCount.Should().Be(1);
        }
    }

    /// <summary>
    /// A long is one entry of a frame, although it takes two local variables.
    /// </summary>
    [TestMethod]
    public void ChopFrameWithLong()
    {
        GetInts([0, 1, StackMapTable.LastChopFrame, 0, 4], maxLocals: 3, "(IJ)V").Should().Equal(0);
    }

    /// <summary>
    /// An attribute that can't be read makes the class file wrong, not only the method.
    /// </summary>
    /// <param name="stackMapTable"></param>
    /// <param name="message"></param>
    [TestMethod]
    [DataRow(new byte[] { 0 }, "StackMapTable format error: access beyond the end of attribute", DisplayName = "half of the number of frames")]
    [DataRow(new byte[] { 0, 2, 4 }, "StackMapTable format error: access beyond the end of attribute", DisplayName = "two frames, but only one is there")]
    [DataRow(new byte[] { 0, 1, 4, 0 }, "StackMapTable format error: wrong attribute size*", DisplayName = "a byte after the last frame")]
    [DataRow(new byte[] { 0, 1, 128 }, "StackMapTable format error: *", DisplayName = "a frame type that doesn't exist")]
    [DataRow(new byte[] { 0, 1, StackMapTable.FullFrame, 0, 4, 0, 1, 9, 0, 0 }, "StackMapTable format error: *", DisplayName = "a type that doesn't exist")]
    [DataRow(new byte[] { 0, 1, StackMapTable.LastChopFrame - 2, 0, 4 }, "StackMapTable format error: chop_frame removes more locals than there are*", DisplayName = "three local variables less than two")]
    [DataRow(new byte[] { 0, 1, StackMapTable.LastAppendFrame, 0, 4, 1, 1, 1 }, "StackMapTable format error: too many locals*", DisplayName = "more local variables than the method has")]
    [DataRow(new byte[] { 0, 1, StackMapTable.FullFrame, 0, 4, 0, 1, (byte)VerificationTypeInfoKind.Object, 0, 1, 0, 0 }, "StackMapTable format error: bad class index*", DisplayName = "a constant that is no class")]
    public void MalformedAttributeFails(byte[] stackMapTable, string message)
    {
        FluentActions.Invoking(() => VerifyFrames(stackMapTable)).Should().Throw<MalformedAttributeException>().WithMessage(message);
    }

    /// <summary>
    /// A tool has changed the code of a class file of Java 6 and left the frames as they were. Then the analyzer infers the types, as HotSpot does.
    /// </summary>
    /// <param name="stackMapTable"></param>
    [TestMethod]
    [DataRow(new byte[] { 0, 1, StackMapTable.LastChopFrame - 2, 0, 4 }, DisplayName = "three local variables less than two")]
    [DataRow(new byte[] { 0, 1, StackMapTable.LastAppendFrame, 0, 4, 1, 1, 1 }, DisplayName = "more local variables than the method has")]
    [DataRow(new byte[] { 0, 1, StackMapTable.FullFrame, 0, 4, 0, 0, 0, 2, IntegerTag, IntegerTag }, DisplayName = "more stack items than the method has")]
    [DataRow(new byte[] { 0, 1, StackMapTable.FullFrame, 0, 4, 0, 1, (byte)VerificationTypeInfoKind.Uninitialized, 0, 0, 0, 0 }, DisplayName = "an object of an instruction that isn't new")]
    [DataRow(new byte[] { 0, 1, 3 }, DisplayName = "a frame inside of an instruction")]
    public void OutdatedAttributeInJava6(byte[] stackMapTable)
    {
        Version = ClassFormatVersion.Java6;
        VerifyFrames(stackMapTable, maxStack: 1).GetMergePoint(2).IsDeclared.Should().BeFalse();

        Version = ClassFormatVersion.Java7;
        FluentActions.Invoking(() => VerifyFrames(stackMapTable, maxStack: 1)).Should().Throw<Exception>();
    }

    /// <summary>
    /// An attribute that can't be read is an error in Java 6, too.
    /// </summary>
    [TestMethod]
    public void MalformedAttributeInJava6Fails()
    {
        Version = ClassFormatVersion.Java6;
        FluentActions.Invoking(() => VerifyFrames([0, 1, 4, 0])).Should().Throw<MalformedAttributeException>();
    }

    /// <summary>
    /// The first frame belongs to code that can't be reached, and declares an uninitialized "this" on the operand stack. The second one has the
    /// same local variables, but an empty operand stack.
    /// </summary>
    [TestMethod]
    public void SameFrameAfterUninitializedThisOnStack()
    {
        var analysis = Verify("()I", (code, tables) =>
        {
            var target = code.DefineLabel();

            code.Goto(target);
            code.Pop().AconstNull().Athrow();
            code.MarkLabel(target).Iconst5().Ireturn();
            tables.StackMapTable = [0, 2, StackMapTable.FullFrame, 0, 3, 0, 0, 0, 1, (byte)VerificationTypeInfoKind.UninitializedThis, 2];
        });
        analysis[1].IsReachable.Should().BeFalse();
        analysis[4].IsReachable.Should().BeTrue();
    }

    /// <summary>
    /// Nothing leads to the loops after the return, so at each of their frames every local variable needs a CIL variable of its own. After the first frame, one
    /// byte is enough to declare them all once more.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    public void TooManyVariablesFail()
    {
        const int LoopCount = 150, LocalCount = 60000;
        const byte SizeOfGoto = 3;

        FluentActions.Invoking(() => Verify("()V", (code, tables) =>
        {
            code.Return();
            for (var i = 0; i < LoopCount; i++)
            {
                var loop = code.DefineLabel();
                code.MarkLabel(loop).Goto(loop);
            }

            byte[] firstFrame = [StackMapTable.FullFrame, 0, 1, LocalCount >> 8, LocalCount & byte.MaxValue, .. Enumerable.Repeat(IntegerTag, LocalCount), 0, 0];
            tables.StackMapTable = [0, LoopCount, .. firstFrame, .. Enumerable.Repeat((byte)(SizeOfGoto - 1), LoopCount - 1)];
        }, maxLocals: LocalCount)).Should().Throw<BytecodeVerificationException>().WithMessage("Too many local variables at too many branch targets*");
    }

    /// <summary>
    /// A frame has to belong to an instruction.
    /// </summary>
    [TestMethod]
    public void FrameInsideOfInstructionFails()
    {
        FluentActions.Invoking(() => VerifyFrames([0, 1, 3])).Should().Throw<BytecodeVerificationException>().WithMessage("StackMapTable error: bad offset (offset 3)");
    }

}
