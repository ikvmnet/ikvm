using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Code that can't be decoded.
/// </summary>
[TestClass]
public class BytecodeDecoderTests : VerifierTestBase
{

    /// <summary>
    /// Verifies a method with bytes that aren't correct instructions. They are at offset 1, and nothing leads there.
    /// </summary>
    /// <param name="bytes"></param>
    void VerifyBytes(params byte[] bytes) => Verify("(I)V", code =>
    {
        code.Return();
        foreach (var value in bytes)
            code.OpCode((OpCode)value);
    });

    /// <summary>
    /// The code ends before the operands of an instruction do, or the instruction after wide is missing.
    /// </summary>
    /// <param name="bytes"></param>
    [TestMethod]
    [DataRow(new[] { (byte)OpCode.Sipush, (byte)0 })]
    [DataRow(new[] { (byte)OpCode.Iload })]
    [DataRow(new[] { (byte)OpCode.Wide })]
    [DataRow(new[] { (byte)OpCode.Wide, (byte)OpCode.Iload, (byte)0 })]
    public void IncompleteInstructionFails(byte[] bytes)
    {
        FluentActions.Invoking(() => VerifyBytes(bytes)).Should().Throw<BytecodeVerificationException>().WithMessage("* (offset 1)");
    }

    /// <summary>
    /// The opcodes above jsr_w don't exist in a class file, and wide only stands before an instruction with a local variable.
    /// </summary>
    /// <param name="bytes"></param>
    /// <param name="message"></param>
    [TestMethod]
    [DataRow(new[] { (byte)202, (byte)OpCode.Return }, "Bad instruction: ca (offset 1)")]
    [DataRow(new[] { (byte)255, (byte)OpCode.Return }, "Bad instruction: ff (offset 1)")]
    [DataRow(new[] { (byte)OpCode.Wide, (byte)OpCode.Nop, (byte)OpCode.Return }, "* (offset 1)")]
    [DataRow(new[] { (byte)OpCode.Wide, (byte)OpCode.Wide, (byte)OpCode.Iload, (byte)0, (byte)1, (byte)OpCode.Return }, "* (offset 1)")]
    public void UnknownInstructionFails(byte[] bytes, string message)
    {
        FluentActions.Invoking(() => VerifyBytes(bytes)).Should().Throw<BytecodeVerificationException>().WithMessage(message);
    }

    /// <summary>
    /// The number of cases in a switch can't be right. In front of each number stand two bytes for the alignment and the default target.
    /// </summary>
    /// <param name="bytes"></param>
    [TestMethod]
    [DataRow(new byte[] { (byte)OpCode.TableSwitch, 0, 0, 0, 0, 0, 19, 0, 0, 0, 5, 0, 0, 0, 4 }, DisplayName = "tableswitch from 5 to 4")]
    [DataRow(new byte[] { (byte)OpCode.TableSwitch, 0, 0, 0, 0, 0, 19, 0, 0, 0, 0, 0, 0, 0, 9 }, DisplayName = "tableswitch with ten targets that are missing")]
    [DataRow(new byte[] { (byte)OpCode.TableSwitch, 0, 0, 0, 0, 0, 19, 128, 0, 0, 0, 127, 255, 255, 255 }, DisplayName = "tableswitch over all numbers")]
    [DataRow(new byte[] { (byte)OpCode.TableSwitch, 0, 0, 0, 0, 0, 19, 0, 0, 0, 0 }, DisplayName = "tableswitch without a highest number")]
    [DataRow(new byte[] { (byte)OpCode.LookupSwitch, 0, 0, 0, 0, 0, 19, 255, 255, 255, 255 }, DisplayName = "lookupswitch with -1 pairs")]
    [DataRow(new byte[] { (byte)OpCode.LookupSwitch, 0, 0, 0, 0, 0, 19, 0, 0, 0, 2, 0, 0, 0, 1 }, DisplayName = "lookupswitch with two pairs that are missing")]
    public void ImpossibleSwitchFails(byte[] bytes)
    {
        FluentActions.Invoking(() => VerifyBytes(bytes)).Should().Throw<BytecodeVerificationException>().WithMessage("* (offset 1)");
    }

    /// <summary>
    /// The bytes that align the operands of a switch had to be 0 before Java 7. Since then they don't matter.
    /// </summary>
    [TestMethod]
    public void PaddingOfSwitch()
    {
        // a tableswitch with one case. Both targets are the instruction after it
        byte[] bytes = [(byte)OpCode.TableSwitch, 0, 1, 0, 0, 0, 19, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 19, (byte)OpCode.Return];

        Version = ClassFormatVersion.Java6;
        FluentActions.Invoking(() => VerifyBytes(bytes)).Should().Throw<BytecodeVerificationException>().WithMessage("Nonzero padding byte in lookupswitch or tableswitch (offset 1)");

        Version = ClassFormatVersion.Java7;
        FluentActions.Invoking(() => VerifyBytes(bytes)).Should().Throw<BytecodeVerificationException>().WithMessage("Expecting a stack map frame (offset 1)");
    }

    /// <summary>
    /// The operand of an instruction is no instruction.
    /// </summary>
    [TestMethod]
    public void BranchIntoInstructionFails()
    {
        FluentActions.Invoking(() => Verify("()V", code =>
        {
            var offset = code.DefineLabel();

            // the bytes of sipush, with a label between them
            code.OpCode(OpCode.Sipush).MarkLabel(offset).OpCode(OpCode.Nop).OpCode(OpCode.Nop);
            code.Pop().Goto(offset);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Illegal target of jump or branch (offset 1)");
    }

    /// <summary>
    /// Class files since Java 7 must not have subroutines, not even where nothing leads.
    /// </summary>
    [TestMethod]
    public void SubroutineSinceJava7Fails()
    {
        Version = ClassFormatVersion.Java7;
        FluentActions.Invoking(() => VerifyBytes((byte)OpCode.Jsr, 0, 3, (byte)OpCode.Return)).Should().Throw<BytecodeVerificationException>().WithMessage("jsr and ret are not supported by this class file version (offset 1)");
        FluentActions.Invoking(() => VerifyBytes((byte)OpCode.Ret, 0)).Should().Throw<BytecodeVerificationException>().WithMessage("jsr and ret are not supported by this class file version (offset 1)");
    }

}
