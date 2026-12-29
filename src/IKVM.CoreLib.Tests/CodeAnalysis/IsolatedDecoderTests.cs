using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Buffers;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// The decoder on its own, without a class file and without types. All that it needs comes from a <see cref="FakeDecoderContext"/>.
/// </summary>
[TestClass]
public class IsolatedDecoderTests
{

    /// <summary>
    /// Decodes a method and lists its instructions, without the end of the code.
    /// </summary>
    /// <param name="jvmClass"></param>
    /// <param name="maxLocals"></param>
    /// <param name="code"></param>
    /// <returns></returns>
    static JvmInstruction[] Decode(FakeClass jvmClass, int maxLocals, params byte[] code)
    {
        var decoder = new BytecodeDecoder<FakeDecoderContext, FakeClassMethod>(new(jvmClass));
        var instructions = decoder.Decode(new() { Code = code, MaxLocals = maxLocals });
        return instructions.GetRange(0, instructions.Count).ToArray();
    }

    /// <summary>
    /// <c>return o == null ? "none" : o.toString();</c>
    /// </summary>
    [TestMethod]
    public void ConditionalExpression()
    {
        var none = new ConstantHandle(ConstantKind.String, 1);
        var toString = new ConstantHandle(ConstantKind.Methodref, 2);
        var bytes = new BlobBuilder();
        var writer = new CodeBuilder(bytes).DefineLabel(out var isObject).DefineLabel(out var end);
        writer.Aload0().IfNonNull(isObject).Ldc(none).Goto(end);
        writer.MarkLabel(isObject).Aload0().InvokeVirtual(toString);
        writer.MarkLabel(end).Areturn();

        var code = Decode(new(ClassFormatVersion.Java8, new(ConstantKind.String), new(ConstantKind.Methodref, "toString")), 1, bytes.ToArray());

        code.Select(i => (i.Offset.Value, i.OpCode)).Should().Equal((0, OpCode.Aload), (1, OpCode.IfNonNull), (4, OpCode.Ldc), (6, OpCode.Goto), (9, OpCode.Aload), (10, OpCode.InvokeVirtual), (13, OpCode.Areturn));
        code[0].LocalIndex.Should().Be(0);
        code[1].BranchTarget.Should().Be(4);
        code[2].Constant.Should().Be(none);
        code[3].BranchTarget.Should().Be(6);
        code[5].Constant.Should().Be(toString);
    }

    /// <summary>
    /// iconst_5, bipush 5 and an ldc of 5 become the same instruction.
    /// </summary>
    [TestMethod]
    public void SameConstantInThreeForms()
    {
        var code = Decode(new(ClassFormatVersion.Java8, new FakeConstant(ConstantKind.Integer, Bits: 5)), 0, (byte)OpCode.Iconst5, (byte)OpCode.Bipush, 5, (byte)OpCode.Ldc, 1);

        code.Select(i => (i.OpCode, i.Int32Constant)).Should().Equal(Enumerable.Repeat((OpCode.Ldc, (int?)5), 3));
    }

    /// <summary>
    /// The class file has no such constant, or it is of the wrong kind.
    /// </summary>
    /// <param name="constantIndex"></param>
    [TestMethod]
    [DataRow((byte)1)]
    [DataRow((byte)2)]
    public void WrongConstantFails(byte constantIndex)
    {
        var jvmClass = new FakeClass(ClassFormatVersion.Java8, new FakeConstant(ConstantKind.Fieldref, "count"));

        FluentActions.Invoking(() => Decode(jvmClass, 0, (byte)OpCode.InvokeStatic, 0, constantIndex)).Should().Throw<BytecodeVerificationException>().WithMessage($"Illegal type at constant pool entry {constantIndex} (offset 0)");
    }

    /// <summary>
    /// Since Java 11 a bootstrap method can compute a constant of any type. Its descriptor says which of the instructions can push it.
    /// </summary>
    /// <param name="descriptor"></param>
    /// <param name="opCode"></param>
    [TestMethod]
    [DataRow("I", OpCode.Ldc)]
    [DataRow("Ljava.lang.String;", OpCode.Ldc)]
    [DataRow("J", OpCode.Ldc2W)]
    [DataRow("D", OpCode.Ldc2W)]
    public void DynamicConstant(string descriptor, OpCode opCode)
    {
        var constant = new FakeConstant(ConstantKind.Dynamic, "constant", Descriptor: descriptor);

        decode(ClassFormatVersion.Java11, opCode).Single().Should().Match<JvmInstruction>(i => i.OpCode == OpCode.Ldc && i.Constant == new ConstantHandle(ConstantKind.Dynamic, 1));

        const string Message = "Illegal type at constant pool entry 1 (offset 0)";
        FluentActions.Invoking(() => decode(ClassFormatVersion.Java11, opCode == OpCode.Ldc ? OpCode.Ldc2W : OpCode.Ldc)).Should().Throw<BytecodeVerificationException>().WithMessage(Message);
        FluentActions.Invoking(() => decode(ClassFormatVersion.Java10, opCode)).Should().Throw<BytecodeVerificationException>().WithMessage(Message);

        JvmInstruction[] decode(ClassFormatVersion version, OpCode actualOpCode) => Decode(new(version, constant), 0, actualOpCode == OpCode.Ldc ? [(byte)OpCode.Ldc, 1] : [(byte)OpCode.Ldc2W, 0, 1]);
    }

    /// <summary>
    /// An instruction knows the constant that it refers to and its kind, for example that a method belongs to an interface.
    /// </summary>
    [TestMethod]
    public void ConstantsOfInstructions()
    {
        var jvmClass = new FakeClass(ClassFormatVersion.Java8, new(ConstantKind.Class, "Point"), new(ConstantKind.Fieldref, "x"), new(ConstantKind.InterfaceMethodref, "run"), new(ConstantKind.InvokeDynamic, "apply"));

        var code = Decode(jvmClass, 0, [
            (byte)OpCode.New, 0, 1,
            (byte)OpCode.GetField, 0, 2,
            (byte)OpCode.InvokeInterface, 0, 3, 1, 0,
            (byte)OpCode.InvokeDynamic, 0, 4, 0, 0,
            (byte)OpCode.Return]);

        code[0].Class.Should().Be(new ClassConstantHandle(1));
        code[1].Field.Should().Be(new FieldrefConstantHandle(2));
        code[2].Method.Should().Be(new RefConstantHandle(ConstantKind.InterfaceMethodref, 3));
        code[3].CallSite.Should().Be(new InvokeDynamicConstantHandle(4));
        code.Take(4).Select(i => i.Constant).Should().Equal(new ClassConstantHandle(1), new FieldrefConstantHandle(2), new InterfaceMethodrefConstantHandle(3), new InvokeDynamicConstantHandle(4));
        code[4].ConstantKind.Should().Be(ConstantKind.Unknown);
    }

    /// <summary>
    /// Several instructions refer to a class, but only ldc pushes its java.lang.Class.
    /// </summary>
    [TestMethod]
    public void OnlyLdcIsClassConstant()
    {
        var jvmClass = new FakeClass(ClassFormatVersion.Java8, new FakeConstant(ConstantKind.Class, "Point"));

        var code = Decode(jvmClass, 0, [
            (byte)OpCode.Ldc, 1,
            (byte)OpCode.New, 0, 1,
            (byte)OpCode.Checkcast, 0, 1,
            (byte)OpCode.InstanceOf, 0, 1,
            (byte)OpCode.Anewarray, 0, 1,
            (byte)OpCode.Return]);

        code.Select(i => i.IsClassConstant).Should().Equal(true, false, false, false, false, false);
    }

    /// <summary>
    /// The method has fewer local variables.
    /// </summary>
    [TestMethod]
    public void WrongLocalVariableFails()
    {
        FluentActions.Invoking(() => Decode(new(ClassFormatVersion.Java8), 1, (byte)OpCode.Iload, 1)).Should().Throw<BytecodeVerificationException>().WithMessage("Illegal local variable number 1 (offset 0)");
    }

}
