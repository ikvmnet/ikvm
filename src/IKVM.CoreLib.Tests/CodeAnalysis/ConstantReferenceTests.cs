using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Which constants an instruction can refer to (JVMS 4.9.1).
/// </summary>
[TestClass]
public class ConstantReferenceTests : VerifierTestBase
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public ConstantReferenceTests()
    {
        // it implements an interface, so that invokespecial can invoke a method of it
        ClassName = "Derived";
        Version = ClassFormatVersion.Java8;
    }

    #region Instructions that push a constant

    /// <summary>
    /// ldc and ldc_w push a constant that takes one unit of the operand stack.
    /// </summary>
    [TestMethod]
    public void LdcOfNumberAndString()
    {
        Version = new(45, 3);
        Verify("()V", code => code.Ldc(Int(100000)).Ldc(Float(1.5f)).LdcW(String("text")).Pop2().Pop().Return());
    }

    /// <summary>
    /// ldc2_w pushes a constant that takes two units.
    /// </summary>
    [TestMethod]
    public void Ldc2OfLongAndDouble()
    {
        Version = new(45, 3);
        Verify("()V", code => code.Ldc2W(Long(5)).Ldc2W(Double(1.5)).Pop2().Pop2().Return());
    }

    /// <summary>
    /// ldc has pushed classes since Java 5.
    /// </summary>
    [TestMethod]
    public void LdcOfClass()
    {
        Version = ClassFormatVersion.Java5;
        Verify("()V", code => code.Ldc(Class("Box")).Pop().Return());

        Version = ClassFormatVersion.Java1_4;
        FluentActions.Invoking(() => Verify("()V", code => code.Ldc(Class("Box")).Pop().Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Illegal type at constant pool entry * (offset 0)");
    }

    /// <summary>
    /// Constants for method handles and method types exist since Java 7. An older class file with one can't be read at all.
    /// </summary>
    [TestMethod]
    public void LdcOfMethodHandleAndMethodType()
    {
        Version = ClassFormatVersion.Java7;
        Verify("()V", code => code.Ldc(GetConstant(ConstantKind.MethodHandle)).Ldc(GetConstant(ConstantKind.MethodType)).Pop2().Return());
    }

    /// <summary>
    /// ldc can't push a constant that takes two units, or one that isn't a value.
    /// </summary>
    [TestMethod]
    [DataRow(ConstantKind.Long)]
    [DataRow(ConstantKind.Double)]
    [DataRow(ConstantKind.Fieldref)]
    [DataRow(ConstantKind.Methodref)]
    [DataRow(ConstantKind.Unknown)]
    public void LdcOfOtherConstantFails(ConstantKind kind)
    {
        FluentActions.Invoking(() => Verify("()V", code => code.LdcW(GetConstant(kind)).Pop().Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Illegal type at constant pool entry * (offset 0)");
    }

    /// <summary>
    /// ldc2_w can't push a constant that takes one unit.
    /// </summary>
    [TestMethod]
    [DataRow(ConstantKind.Integer)]
    [DataRow(ConstantKind.Float)]
    [DataRow(ConstantKind.String)]
    [DataRow(ConstantKind.Class)]
    public void Ldc2OfOtherConstantFails(ConstantKind kind)
    {
        FluentActions.Invoking(() => Verify("()V", code => code.Ldc2W(GetConstant(kind)).Pop2().Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Illegal type at constant pool entry * (offset 0)");
    }

    #endregion

    #region Instructions with a symbolic reference

    /// <summary>
    /// Each instruction needs a certain kind of constant.
    /// </summary>
    [TestMethod]
    [DataRow(OpCode.GetStatic, ConstantKind.Fieldref)]
    [DataRow(OpCode.PutStatic, ConstantKind.Fieldref)]
    [DataRow(OpCode.GetField, ConstantKind.Fieldref)]
    [DataRow(OpCode.PutField, ConstantKind.Fieldref)]
    [DataRow(OpCode.InvokeVirtual, ConstantKind.Methodref)]
    [DataRow(OpCode.InvokeSpecial, ConstantKind.Methodref, ConstantKind.InterfaceMethodref)]
    [DataRow(OpCode.InvokeStatic, ConstantKind.Methodref, ConstantKind.InterfaceMethodref)]
    [DataRow(OpCode.InvokeInterface, ConstantKind.InterfaceMethodref)]
    [DataRow(OpCode.InvokeDynamic, ConstantKind.InvokeDynamic)]
    [DataRow(OpCode.New, ConstantKind.Class)]
    [DataRow(OpCode.Anewarray, ConstantKind.Class)]
    [DataRow(OpCode.Checkcast, ConstantKind.Class)]
    [DataRow(OpCode.InstanceOf, ConstantKind.Class)]
    public void InstructionNeedsConstant(OpCode opCode, params ConstantKind[] kinds)
    {
        foreach (var kind in s_kinds)
        {
            // the code is always wrong: at the latest after the instruction, something is missing on the operand stack
            FluentActions.Invoking(() => Verify("()V", code => WriteReference(code, opCode, GetConstant(kind)).Pop().Pop().Return()))
                .Should().Throw<BytecodeVerificationException>().WithMessage(kinds.Contains(kind) ? "Operand stack underflow (offset *)" : "Illegal type at constant pool entry * (offset 0)");
        }
    }

    /// <summary>
    /// Methods of an interface can be static, or be invoked by invokespecial, since Java 8.
    /// </summary>
    [TestMethod]
    [DataRow(OpCode.InvokeStatic)]
    [DataRow(OpCode.InvokeSpecial)]
    public void MethodOfInterfaceBeforeJava8Fails(OpCode opCode)
    {
        Version = ClassFormatVersion.Java7;
        FluentActions.Invoking(() => Verify("()V", code => WriteReference(code, opCode, GetConstant(ConstantKind.InterfaceMethodref)).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Illegal type at constant pool entry * (offset 0)");
    }

    /// <summary>
    /// Only invokespecial can invoke a constructor. A class file whose constants name a class initializer can't be read at all.
    /// </summary>
    [TestMethod]
    [DataRow(OpCode.InvokeVirtual)]
    [DataRow(OpCode.InvokeStatic)]
    [DataRow(OpCode.InvokeInterface)]
    [DataRow(OpCode.InvokeDynamic)]
    public void InvocationOfConstructorFails(OpCode opCode)
    {
        FluentActions.Invoking(() => Verify("()V", code => WriteReference(code, opCode, getMethod()).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Illegal call to internal method <init> (offset 0)");

        ConstantHandle getMethod() => opCode switch
        {
            OpCode.InvokeInterface => InterfaceMethod("Shape", "<init>", "()V"),
            OpCode.InvokeDynamic => CallSite("<init>", "()V", StaticMethodHandle("Bootstrap", "plain", "()V")),
            _ => Method("Box", "<init>", "()V"),
        };
    }

    /// <summary>
    /// The last operand byte of invokeinterface has to be 0.
    /// </summary>
    [TestMethod]
    public void UnusedOperandByteOfInvokeInterface()
    {
        FluentActions.Invoking(() => Verify("(LShape;)V", code => code.Aload0().InvokeInterface(InterfaceMethod("Shape", "draw", "()V"), 1, 1).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Fourth operand byte of invokeinterface must be zero (offset 1)");
    }

    /// <summary>
    /// The last two operand bytes of invokedynamic have to be 0.
    /// </summary>
    [TestMethod]
    public void UnusedOperandBytesOfInvokeDynamic()
    {
        FluentActions.Invoking(() => Verify("()V", code => code.Nop().InvokeDynamic(GetConstant(ConstantKind.InvokeDynamic), 0, 1).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Third and fourth operand bytes of invokedynamic must be zero (offset 1)");
    }

    /// <summary>
    /// invokeinterface repeats how many units its arguments take.
    /// </summary>
    [TestMethod]
    [DataRow(1)]
    [DataRow(2)]
    [DataRow(4)]
    public void WrongArgumentCountOfInvokeInterfaceFails(int count)
    {
        FluentActions.Invoking(() => Verify("(LShape;)V", code => code.Aload0().Iconst1().Iconst2().InvokeInterface(InterfaceMethod("Shape", "move", "(II)V"), (byte)count, 0).Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent args count operand in invokeinterface (offset 3)");
    }

    #endregion

    #region Arrays

    /// <summary>
    /// new can't create an array.
    /// </summary>
    [TestMethod]
    [DataRow("[LBox;")]
    [DataRow("[[I")]
    public void NewOfArrayFails(string className)
    {
        FluentActions.Invoking(() => Verify("()V", code => code.New(Class(className)).Pop().Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Illegal new instruction, the class is an array class (offset 0)");
    }

    /// <summary>
    /// newarray only knows the primitive types.
    /// </summary>
    [TestMethod]
    [DataRow(3)]
    [DataRow(12)]
    public void NewarrayOfUnknownTypeFails(int type)
    {
        FluentActions.Invoking(() => Verify("()V", code => code.Iconst1().Newarray((byte)type).Pop().Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage($"Illegal newarray instruction, unknown type {type} (offset 1)");
    }

    /// <summary>
    /// An array has up to 255 dimensions.
    /// </summary>
    [TestMethod]
    public void AnewarrayWithTooManyDimensionsFails()
    {
        Verify("()V", code => code.Iconst1().Anewarray(Class(new string('[', 254) + "I")).Pop().Return());

        FluentActions.Invoking(() => Verify("()V", code => code.Iconst1().Anewarray(Class(new string('[', 255) + "I")).Pop().Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Illegal anewarray instruction, array has more than 255 dimensions (offset 1)");
    }

    /// <summary>
    /// multianewarray can create fewer dimensions than the array has, but at least one.
    /// </summary>
    [TestMethod]
    public void DimensionsOfMultianewarray()
    {
        Verify("()V", code => code.Iconst1().Iconst1().Multianewarray(Class("[[I"), 2).Pop().Return());
        Verify("()V", code => code.Iconst1().Multianewarray(Class("[[I"), 1).Pop().Return());

        FluentActions.Invoking(() => Verify("()V", code => code.Multianewarray(GetConstant(ConstantKind.Fieldref), 1).Pop().Return()))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Illegal type at constant pool entry * (offset 0)");
        foreach (var (className, dimensions) in new[] { ("[[I", 3), ("[[I", 0), ("Box", 1) })
            FluentActions.Invoking(() => Verify("()V", code => code.Multianewarray(Class(className), (byte)dimensions).Pop().Return()))
                .Should().Throw<BytecodeVerificationException>().WithMessage($"Illegal dimension in multianewarray instruction: {dimensions} (offset 0)");
    }

    #endregion

    /// <summary>
    /// The kinds of constants that <see cref="GetConstant"/> knows.
    /// </summary>
    static readonly ConstantKind[] s_kinds =
    [
        ConstantKind.Integer,
        ConstantKind.Float,
        ConstantKind.Long,
        ConstantKind.Double,
        ConstantKind.String,
        ConstantKind.Class,
        ConstantKind.Fieldref,
        ConstantKind.Methodref,
        ConstantKind.InterfaceMethodref,
        ConstantKind.MethodType,
        ConstantKind.MethodHandle,
        ConstantKind.InvokeDynamic,
        ConstantKind.Unknown,
    ];

    /// <summary>
    /// Gets a constant of a kind.
    /// </summary>
    /// <param name="kind">The kind, or <see cref="ConstantKind.Unknown"/> for the index 0, which no constant has.</param>
    /// <returns></returns>
    ConstantHandle GetConstant(ConstantKind kind) => kind switch
    {
        ConstantKind.Integer => Int(5),
        ConstantKind.Float => Float(5),
        ConstantKind.Long => Long(5),
        ConstantKind.Double => Double(5),
        ConstantKind.String => String("text"),
        ConstantKind.Class => Class("Box"),
        ConstantKind.Fieldref => Field("Subject", "count", "I"),
        ConstantKind.Methodref => Method("Derived", "name", "()V"),
        ConstantKind.InterfaceMethodref => InterfaceMethod("Named", "name", "()V"),
        ConstantKind.MethodType => Constants.GetOrAddMethodType("()V"),
        ConstantKind.MethodHandle => StaticMethodHandle("Lib", "work", "()V"),
        ConstantKind.InvokeDynamic => CallSite("run", "()V", StaticMethodHandle("Bootstrap", "plain", "()V")),
        ConstantKind.Unknown => ConstantHandle.Nil,
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    /// <summary>
    /// Writes an instruction that refers to a constant.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="opCode"></param>
    /// <param name="constant"></param>
    /// <returns></returns>
    static CodeBuilder WriteReference(CodeBuilder code, OpCode opCode, ConstantHandle constant) => opCode switch
    {
        OpCode.GetStatic => code.GetStatic(constant),
        OpCode.PutStatic => code.PutStatic(constant),
        OpCode.GetField => code.GetField(constant),
        OpCode.PutField => code.PutField(constant),
        OpCode.InvokeVirtual => code.InvokeVirtual(constant),
        OpCode.InvokeSpecial => code.InvokeSpecial(constant),
        OpCode.InvokeStatic => code.InvokeStatic(constant),
        OpCode.InvokeInterface => code.InvokeInterface(constant, 1, 0),
        OpCode.InvokeDynamic => code.InvokeDynamic(constant, 0, 0),
        OpCode.New => code.New(constant),
        OpCode.Anewarray => code.Anewarray(constant),
        OpCode.Checkcast => code.Checkcast(constant),
        OpCode.InstanceOf => code.InstanceOf(constant),
        _ => throw new ArgumentOutOfRangeException(nameof(opCode)),
    };

}
