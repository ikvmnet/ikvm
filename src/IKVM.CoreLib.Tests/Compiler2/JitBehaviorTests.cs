using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// What the compiler has to do because of the JITs of .NET.
/// </summary>
[TestClass]
public class JitBehaviorTests : CompilerTestBase
{

    /// <summary>
    /// The JIT could replace a call and ret by a jump. Then the method would be missing in stack traces, so a nop stands between them.
    /// </summary>
    [TestMethod]
    public void NopAfterLastCall()
    {
        Compile("()I", code => code.InvokeStatic(Method("Lib", "next", "()I")).Ireturn()).Cil.Should().Equal(
            "call Lib.next",
            "nop",
            "ret");
    }

    /// <summary>
    /// <c>if (0 == x) { } else if (x &gt; 0) { } else work();</c> The JIT of .NET 8 and 9 makes one condition of the two. If the first one was a bne.un, a negative
    /// number would be greater than 0.
    /// </summary>
    [TestMethod]
    [DataRow(-1, true)]
    [DataRow(0, false)]
    [DataRow(1, false)]
    public void IntIsComparedWithZeroTwice(int number, bool isNegative)
    {
        Settings = new() { IsOptimized = true };
        var method = Compile("(I)V", code =>
        {
            var other = code.DefineLabel();
            var negative = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iconst0().Iload0().IfIcmpne(other);
            code.Goto(end);
            code.MarkLabel(other).Iload0().Ifle(negative);
            code.Goto(end);
            code.MarkLabel(negative).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(end).Return();
        });

        method.Cil.Should().StartWith(["ldc.i4 0", "ldarg 0", "ceq", "brfalse L0"]);
        method.CreateDelegate<Action<int>>()(number);
        Lib.Said.Should().HaveCount(isNegative ? 1 : 0);
    }

    /// <summary>
    /// The same with a long, and with the 0 on the other side.
    /// </summary>
    [TestMethod]
    [DataRow(-1, true)]
    [DataRow(0, false)]
    [DataRow(1, false)]
    public void LongIsComparedWithZeroTwice(long number, bool isNegative)
    {
        Settings = new() { IsOptimized = true };
        var method = Compile("(J)V", code =>
        {
            var other = code.DefineLabel();
            var negative = code.DefineLabel();
            var end = code.DefineLabel();

            code.Lload0().Lconst0().Lcmp().Ifne(other);
            code.Goto(end);
            code.MarkLabel(other).Lload0().Lconst0().Lcmp().Ifle(negative);
            code.Goto(end);
            code.MarkLabel(negative).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(end).Return();
        });

        method.Cil.Should().StartWith(["ldarg 0", "ldc.i8 0", "ceq", "brfalse L0"]);
        method.CreateDelegate<Action<long>>()(number);
        Lib.Said.Should().HaveCount(isNegative ? 1 : 0);
    }

    /// <summary>
    /// The result of the last call is dropped.
    /// </summary>
    [TestMethod]
    public void UnusedResultOfLastCall()
    {
        Compile("()V", code => code.InvokeStatic(Method("Lib", "next", "()I")).Istore0().Return()).Cil.Should().Equal(
            "call Lib.next",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The result of the last call decides about a branch that leads to the next instruction, as for an if without a body.
    /// </summary>
    [TestMethod]
    public void BranchToNextInstructionAfterLastCall()
    {
        Compile("()V", code =>
        {
            var next = code.DefineLabel();

            code.InvokeStatic(Method("Lib", "next", "()I")).Ifeq(next);
            code.MarkLabel(next).Return();
        }).Cil.Should().Equal(
            "call Lib.next",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// After the last call a local variable is incremented that isn't used any more, so nothing is written for that.
    /// </summary>
    [TestMethod]
    public void UnusedIncrementAfterLastCall()
    {
        Compile("(I)V", code => code.InvokeStatic(Method("Lib", "work", "()V")).Iinc(0, 1).Return()).Cil.Should().Equal(
            "call Lib.work",
            "leave L0",
            "L0:",
            "ret");
        Compile("(I)I", code => code.InvokeStatic(Method("Lib", "next", "()I")).Iinc(0, 1).Ireturn()).Cil.Should().Equal(
            "call Lib.next",
            "nop",
            "ret");
    }

    /// <summary>
    /// <c>try { work(); } finally { close(); }</c> at the end of a method, which is the example in the README of the compiler. In the Java code the exception
    /// handler stands between the last call and the return, but in the CIL nothing does.
    /// </summary>
    [TestMethod]
    public void LastCallInFinallyBlock()
    {
        Compile("()V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();
            var exit = code.DefineLabel();

            code.MarkLabel(start).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(end).InvokeStatic(Method("Lib", "close", "()V")).Goto(exit);
            code.MarkLabel(handler).Astore0().InvokeStatic(Method("Lib", "close", "()V")).Aload0().Athrow();
            code.MarkLabel(exit).Return();
            tables.Catch(start, end, handler);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "call Lib.close",
            "endfinally",
            "end",
            "L0:",
            "call Lib.close",
            "leave L1",
            "L1:",
            "ret");
    }

    /// <summary>
    /// The finally block at the end of the method doesn't end with a call, so nothing has to stand before ret.
    /// </summary>
    [TestMethod]
    public void StoreAtEndOfFinallyBlock()
    {
        Compile(AccessFlag.Public, "set", "()V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();
            var exit = code.DefineLabel();

            code.MarkLabel(start).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(end).Aload0().Iconst1().PutField(Field("Subject", "count", "I")).Goto(exit);
            code.MarkLabel(handler).Astore1().Aload0().Iconst1().PutField(Field("Subject", "count", "I")).Aload1().Athrow();
            code.MarkLabel(exit).Return();
            tables.Catch(start, end, handler);
        }).Cil.Should().EndWith(["stfld Subject.count", "ret"]);
    }

    /// <summary>
    /// A volatile long is stored by a method of the runtime, and that is a call like any other.
    /// </summary>
    [TestMethod]
    public void VolatileLongAtEnd()
    {
        Compile(AccessFlag.Public, "set", "(J)V", (code, _) => code.Aload0().Lload1().PutField(Field("Subject", "volatileLong", "J")).Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "call setVolatileLong",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The constructor can throw, but the JIT never replaces newobj.
    /// </summary>
    [TestMethod]
    public void LastConstructorCall()
    {
        Compile("()V", code => code.New(Class("Box")).Dup().InvokeSpecial(Method("Box", "<init>", "()V")).Pop().Return()).Cil.Should().Equal(
            "newobj Box",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The JIT never replaces newobj, so nothing has to stand before ret.
    /// </summary>
    [TestMethod]
    public void NewObjectAsResult()
    {
        Compile("()Ljava/lang/Object;", code => code.New(Class("Box")).Dup().InvokeSpecial(Method("Box", "<init>", "()V")).Areturn()).Cil.Should().Equal(
            "newobj Box",
            "ret");
    }

    /// <summary>
    /// A store after the call prevents a tail call as well.
    /// </summary>
    [TestMethod]
    public void StoreAfterLastCall()
    {
        Compile(AccessFlag.Public, "set", "()V", (code, _) => code.Aload0().InvokeStatic(Method("Lib", "next", "()I")).PutField(Field("Subject", "count", "I")).Return()).Cil.Should().Equal(
            "ldarg 0",
            "call Lib.next",
            "stfld Subject.count",
            "ret");
    }

    /// <summary>
    /// The JIT of .NET Framework can compute with more precision than a float has, so every result is rounded.
    /// </summary>
    [TestMethod]
    public void FloatsAreRounded()
    {
        Settings = new() { UsesExtendedPrecision = true };
        Compile("(FF)F", code => code
            .Fload0().Fload1().Fmul().Fload1().Fadd().InvokeStatic(Method("Lib", "getFloat", "(F)F"))
            .Freturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "mul",
            "conv.r4",
            "ldarg 1",
            "add",
            "conv.r4",
            "call Lib.getFloat",
            "conv.r4",
            "ret");
    }

    /// <summary>
    /// Every arithmetic instruction needs it.
    /// </summary>
    /// <param name="type">The descriptor of the numbers.</param>
    /// <param name="conversion">The instruction that rounds the result.</param>
    /// <param name="opCodes"></param>
    [TestMethod]
    [DataRow("F", "conv.r4", OpCode.Fadd, OpCode.Fsub, OpCode.Fmul, OpCode.Fdiv, OpCode.Frem)]
    [DataRow("D", "conv.r8", OpCode.Dadd, OpCode.Dsub, OpCode.Dmul, OpCode.Ddiv, OpCode.Drem)]
    public void EveryResultIsRounded(string type, string conversion, params OpCode[] opCodes)
    {
        Settings = new() { UsesExtendedPrecision = true };
        foreach (var opCode in opCodes)
        {
            var method = type == "F"
                ? Compile("(F)F", code => code.Fload0().Fload0().OpCode(opCode).Freturn())
                : Compile("(D)D", code => code.Dload0().Dload0().OpCode(opCode).Dreturn());

            method.Cil.Should().Equal("ldarg 0", "ldarg 0", opCode.ToString().Substring(1).ToLowerInvariant(), conversion, "ret");
        }
    }

    /// <summary>
    /// The other types are always exact.
    /// </summary>
    [TestMethod]
    public void IntsAreNotRounded()
    {
        Settings = new() { UsesExtendedPrecision = true };
        Compile("(IJ)J", code => code.Iload0().Iload0().Iadd().I2l().Lload1().Lmul().Lreturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 0",
            "add",
            "conv.i8",
            "ldarg 1",
            "mul",
            "ret");
    }

    /// <summary>
    /// Other JITs compute with the precision of the type.
    /// </summary>
    [TestMethod]
    public void NothingIsRoundedWithoutExtendedPrecision()
    {
        Compile("(FD)D", code => code.Fload0().Fload0().Fmul().F2d().Dload1().Dadd().Dreturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 0",
            "mul",
            "conv.r8",
            "ldarg 1",
            "add",
            "ret");
    }

    /// <summary>
    /// Some JITs convert a long to a double first, which rounds it twice. So a method of the runtime does it.
    /// </summary>
    [TestMethod]
    public void LongIsConvertedToFloatByRuntime()
    {
        Compile("(J)F", code => code.Lload0().L2f().Freturn()).Cil.Should().Equal(
            "ldarg 0",
            "call L2f",
            "ret");
    }

    /// <summary>
    /// A nop doesn't keep the 64-bit JIT of .NET Framework from making a tail call.
    /// </summary>
    [TestMethod]
    public void ResultOfLastCallForFramework()
    {
        Settings = new() { IgnoresNopBeforeReturn = true };
        Compile("()I", code => code.InvokeStatic(Method("Lib", "next", "()I")).Ireturn()).Cil.Should().Equal(
            "call Lib.next",
            "ldnull",
            "pop",
            "ret");
    }

    /// <summary>
    /// If the result of the last call isn't used, the code is the same for all JITs.
    /// </summary>
    [TestMethod]
    public void PoppedResultOfLastCall()
    {
        foreach (var ignoresNop in new[] { false, true })
        {
            Settings = new() { IgnoresNopBeforeReturn = ignoresNop };
            Compile("()V", code => code.InvokeStatic(Method("Lib", "next", "()I")).Pop().Return()).Cil.Should().Equal("call Lib.next", "pop", "leave L0", "L0:", "ret");
        }
    }

}
