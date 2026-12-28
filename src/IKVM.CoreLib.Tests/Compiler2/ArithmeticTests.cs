using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Arithmetic and logical instructions, and conversions of numbers.
/// </summary>
[TestClass]
public class ArithmeticTests : CompilerTestBase
{

    /// <summary>
    /// An addition is one instruction in both languages.
    /// </summary>
    [TestMethod]
    public void AdditionIsSingleInstruction()
    {
        Compile("(II)I", code => code.Iload0().Iload1().Iadd().Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "add",
            "ret");
    }

    /// <summary>
    /// .NET throws an exception if the lowest number is divided by -1, Java doesn't. So the divisor is looked at, unless it is another
    /// constant.
    /// </summary>
    [TestMethod]
    public void DivisionByUnknownNumberIsGuarded()
    {
        Compile("(II)I", code => code.Iload0().Iload1().Idiv().Bipush(10).Irem().Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "dup",
            "ldc.i4 -1",
            "bne.un L0",
            "pop",
            "neg",
            "br L1",
            "L0:",
            "div",
            "L1:",
            "ldc.i4 10",
            "rem",
            "ret");
    }

    /// <summary>
    /// -1 is the only constant for which .NET divides differently.
    /// </summary>
    [TestMethod]
    public void DivisionByConstantMinusOneIsGuarded()
    {
        Compile("(IJ)J", code => code.Iload0().IconstM1().Idiv().I2l().Lload1().Ldc2W(Long(-1)).Lrem().Ladd().Lreturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 -1",
            "dup",
            "ldc.i4 -1",
            "bne.un L0",
            "pop",
            "neg",
            "br L1",
            "L0:",
            "div",
            "L1:",
            "conv.i8",
            "ldarg 1",
            "ldc.i8 -1",
            "dup",
            "ldc.i4 -1",
            "conv.i8",
            "bne.un L2",
            "pop",
            "pop",
            "ldc.i4 0",
            "conv.i8",
            "br L3",
            "L2:",
            "rem",
            "L3:",
            "add",
            "ret");
    }

    /// <summary>
    /// The JIT of .NET Framework forgets to throw in 64-bit code if the divisor is a constant 0 and the long was an int before.
    /// </summary>
    [TestMethod]
    public void DivisionByConstantZeroThrows()
    {
        // a remainder by a constant 0 throws. .NET Framework forgets that in 64 bits when the long was an int
        var method = Compile("(I)J", code => code.Iload0().I2l().Lstore1().Lload1().Lconst0().Lrem().Lreturn()).CreateDelegate<Func<int, long>>();
        method.Invoking(m => m(5)).Should().Throw<DivideByZeroException>();
        method.Invoking(m => m(-1)).Should().Throw<DivideByZeroException>();

        // the same without a local
        var method1 = Compile("(I)J", code => code.Iload0().I2l().Lconst0().Lrem().Lreturn()).CreateDelegate<Func<int, long>>();
        method1.Invoking(m => m(5)).Should().Throw<DivideByZeroException>();
        method1.Invoking(m => m(-1)).Should().Throw<DivideByZeroException>();

        // the same divided
        var method2 = Compile("(I)J", code => code.Iload0().I2l().Lconst0().Ldiv().Lreturn()).CreateDelegate<Func<int, long>>();
        method2.Invoking(m => m(5)).Should().Throw<DivideByZeroException>();

        // the same with int
        var method3 = Compile("(B)I", code => code.Iload0().Iconst0().Irem().Ireturn()).CreateDelegate<Func<byte, int>>();
        method3.Invoking(m => m((byte)5)).Should().Throw<DivideByZeroException>();
    }

    /// <summary>
    /// The quotient overflows, and the remainder is 0.
    /// </summary>
    [TestMethod]
    public void LowestNumberCanBeDividedByMinusOne()
    {
        var method = Compile("(II)I", code => code.Iload0().Iload1().Idiv().Ireturn()).CreateDelegate<Func<int, int, int>>();
        method(7, 2).Should().Be(3);
        method(-7, 2).Should().Be(-3);
        method(int.MinValue, -1).Should().Be(-2147483648);
        method.Invoking(m => m(1, 0)).Should().Throw<DivideByZeroException>();
    }

    /// <summary>
    /// Java only takes the lowest five or six bits of the distance (JLS 15.19).
    /// </summary>
    [TestMethod]
    public void ShiftUsesLowBitsOfDistance()
    {
        Compile("(JI)J", code => code.Lload0().Iload2().Lshl().Bipush(63).Lshr().Bipush(64).Lushr().Lreturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldc.i4 63",
            "and",
            "shl",
            "ldc.i4 63",
            "shr",
            "ldc.i4 64",
            "ldc.i4 63",
            "and",
            "shr.un",
            "ret");
    }

    /// <summary>
    /// A constant distance that isn't too large is used as it is.
    /// </summary>
    [TestMethod]
    public void ShiftByConstantNeedsNoMask()
    {
        Compile("(I)I", code => code.Iload0().Iconst0().Ishl().Bipush(32).Ishr().Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 0",
            "shl",
            "ldc.i4 32",
            "ldc.i4 31",
            "and",
            "shr",
            "ret");
    }

    /// <summary>
    /// All instructions that push a number or null.
    /// </summary>
    [TestMethod]
    public void EveryInstructionForConstants()
    {
        Compile("()V", code => code
            .Ldc(Int(100000)).Ldc(Float(1.5F)).Ldc2W(Long(7)).Ldc2W(Double(0.25)).Ldc(String("text")).InvokeStatic(Method("Lib", "use", "(IFJDLjava/lang/String;)V"))
            .Return()).Cil.Should().Equal(
            "ldc.i4 100000",
            "ldc.r4 1.5",
            "ldc.i8 7",
            "ldc.r8 0.25",
            "ldstr \"text\"",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The components of a char array are unsigned, those of a short array are signed.
    /// </summary>
    [TestMethod]
    public void CharIsUnsignedAndShortIsSigned()
    {
        Compile("([C[S)I", code => code.Aload0().Iconst0().Caload().Aload1().Iconst0().Saload().Iadd().Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 0",
            "ldelem.u2",
            "ldarg 1",
            "ldc.i4 0",
            "ldelem.i2",
            "add",
            "ret");
    }

    /// <summary>
    /// Another mask than 255 doesn't turn the load of a byte into an unsigned one.
    /// </summary>
    [TestMethod]
    public void OnlyMask255MakesByteUnsigned()
    {
        Compile("([B)I", code => code.Aload0().Iconst0().Baload().Bipush(127).Iand().Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 0",
            "ldelem.i1",
            "ldc.i4 127",
            "and",
            "ret");
    }

    /// <summary>
    /// No comparison with a NaN is true, whichever of the two instructions the compiler has chosen.
    /// </summary>
    [TestMethod]
    public void ComparisonWithNaN()
    {
        var method = Compile("(DD)I", code =>
        {
            var no = code.DefineLabel();

            code.Dload0().Dload2().Dcmpg().Ifge(no);
            code.Iconst1().Ireturn();
            code.MarkLabel(no);
            code.Iconst0().Ireturn();
        }).CreateDelegate<Func<double, double, int>>();
        method(1.0, 2.0).Should().Be(1);
        method(2.0, 1.0).Should().Be(0);
        method(1.0, 1.0).Should().Be(0);
        method(double.NaN, 1.0).Should().Be(0);
        method(1.0, double.NaN).Should().Be(0);
    }

    /// <summary>
    /// 1 and 3 would also fit in a float. But .NET computes with two floats as with floats, even if the result is a double.
    /// </summary>
    [TestMethod]
    public void DoublesAreNotComputedAsFloats()
    {
        var divide = Compile("()D", code => code.Dconst1().Ldc2W(Double(3)).Ddiv().Dreturn()).CreateDelegate<Func<double>>();
        divide().Should().Be(1.0 / 3);
    }

    /// <summary>
    /// An int is cut to its lowest 8 or 16 bits, and only a char has no sign.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="number"></param>
    /// <param name="result"></param>
    [TestMethod]
    [DataRow(OpCode.I2b, 128, -128)]
    [DataRow(OpCode.I2b, -1, -1)]
    [DataRow(OpCode.I2b, 65536, 0)]
    [DataRow(OpCode.I2c, 128, 128)]
    [DataRow(OpCode.I2c, -1, 65535)]
    [DataRow(OpCode.I2c, 65536, 0)]
    [DataRow(OpCode.I2s, 128, 128)]
    [DataRow(OpCode.I2s, -1, -1)]
    [DataRow(OpCode.I2s, 65536, 0)]
    public void ConversionToSmallType(OpCode opCode, int number, int result)
    {
        Compile("(I)I", code => code.Iload0().OpCode(opCode).Ireturn()).CreateDelegate<Func<int, int>>()(number).Should().Be(result);
    }

    /// <summary>
    /// The logical instructions, and the shift that fills with zeros.
    /// </summary>
    [TestMethod]
    public void LogicalInstructions()
    {
        foreach (var (opCode, result) in new[] { (OpCode.Iand, 0b1000), (OpCode.Ior, 0b1110), (OpCode.Ixor, 0b0110) })
            Compile("(II)I", code => code.Iload0().Iload1().OpCode(opCode).Ireturn()).CreateDelegate<Func<int, int, int>>()(0b1100, 0b1010).Should().Be(result);

        Compile("(I)I", code => code.Iload0().Iconst4().Iushr().Ireturn()).CreateDelegate<Func<int, int>>()(-1).Should().Be(0x0FFFFFFF);
    }

    /// <summary>
    /// The conversion of a number that is too large, or a NaN, is different in Java and .NET (JLS 5.1.3). So the runtime does it.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="descriptor"></param>
    /// <param name="method">The method of the runtime.</param>
    [TestMethod]
    [DataRow(OpCode.F2i, "(F)I", "F2i")]
    [DataRow(OpCode.F2l, "(F)J", "F2l")]
    [DataRow(OpCode.D2i, "(D)I", "D2i")]
    [DataRow(OpCode.D2l, "(D)J", "D2l")]
    public void ConversionToInteger(OpCode opCode, string descriptor, string method)
    {
        Compile(descriptor, code =>
        {
            code.OpCode(descriptor[1] == 'F' ? OpCode.Fload0 : OpCode.Dload0);
            code.OpCode(opCode);
            code.OpCode(descriptor[3] == 'I' ? OpCode.Ireturn : OpCode.Lreturn);
        }).Cil.Should().Equal("ldarg 0", "call " + method, "ret");
    }

    /// <summary>
    /// The constants that have their own instructions.
    /// </summary>
    [TestMethod]
    public void FloatConstants()
    {
        Compile("()F", code => code.Fconst0().Fconst1().Fadd().Fconst2().Fadd().Freturn()).Cil.Should().Equal(
            "ldc.r4 0",
            "ldc.r4 1",
            "add",
            "ldc.r4 2",
            "add",
            "ret");
    }

}
