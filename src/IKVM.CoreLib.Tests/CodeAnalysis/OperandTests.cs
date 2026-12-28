using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// The types of the operands that the instructions take (JVMS 6.5). In all tests the parameters of the method are the operands: it loads
/// them, and then executes the instruction.
/// </summary>
[TestClass]
public class OperandTests : VerifierTestBase
{

    /// <summary>
    /// The types that are tried instead of the right one.
    /// </summary>
    static readonly string[] s_types = ["I", "J", "F", "D", "LBox;", "[I", "[J", "[B", "[LBox;"];

    /// <summary>
    /// The parameters of the methods that access local variables, and the first local variable of each.
    /// </summary>
    static readonly (string Type, int Index)[] s_locals = [("I", 0), ("J", 1), ("F", 3), ("D", 4), ("LBox;", 6)];

    #region Operand stack

    /// <summary>
    /// Every instruction is tried with the right operands, with one too few, and with every other type in place of each of them.
    /// </summary>
    /// <param name="operands">The descriptors of the operands, with spaces between them.</param>
    /// <param name="opCodes">The instructions that take these operands.</param>
    [TestMethod]
    [DataRow("I", OpCode.I2l, OpCode.I2f, OpCode.I2d, OpCode.I2b, OpCode.I2c, OpCode.I2s, OpCode.Ineg, OpCode.Istore1)]
    [DataRow("I", OpCode.Ifeq, OpCode.Ifne, OpCode.Iflt, OpCode.Ifge, OpCode.Ifgt, OpCode.Ifle, OpCode.Newarray, OpCode.Anewarray, OpCode.Ireturn)]
    [DataRow("J", OpCode.L2i, OpCode.L2f, OpCode.L2d, OpCode.Lneg, OpCode.Lstore1, OpCode.Lreturn)]
    [DataRow("F", OpCode.F2i, OpCode.F2l, OpCode.F2d, OpCode.Fneg, OpCode.Fstore1, OpCode.Freturn)]
    [DataRow("D", OpCode.D2i, OpCode.D2l, OpCode.D2f, OpCode.Dneg, OpCode.Dstore1, OpCode.Dreturn)]
    [DataRow("I I", OpCode.Iadd, OpCode.Isub, OpCode.Imul, OpCode.Idiv, OpCode.Irem, OpCode.Iand, OpCode.Ior, OpCode.Ixor, OpCode.Ishl, OpCode.Ishr, OpCode.Iushr)]
    [DataRow("I I", OpCode.IfIcmpeq, OpCode.IfIcmpne, OpCode.IfIcmplt, OpCode.IfIcmpge, OpCode.IfIcmpgt, OpCode.IfIcmple)]
    [DataRow("J J", OpCode.Ladd, OpCode.Lsub, OpCode.Lmul, OpCode.Ldiv, OpCode.Lrem, OpCode.Land, OpCode.Lor, OpCode.Lxor, OpCode.Lcmp)]
    [DataRow("J I", OpCode.Lshl, OpCode.Lshr, OpCode.Lushr)]
    [DataRow("F F", OpCode.Fadd, OpCode.Fsub, OpCode.Fmul, OpCode.Fdiv, OpCode.Frem, OpCode.Fcmpl, OpCode.Fcmpg)]
    [DataRow("D D", OpCode.Dadd, OpCode.Dsub, OpCode.Dmul, OpCode.Ddiv, OpCode.Drem, OpCode.Dcmpl, OpCode.Dcmpg)]
    [DataRow("Ljava/lang/Object;", OpCode.Checkcast, OpCode.InstanceOf, OpCode.IfNull, OpCode.IfNonNull, OpCode.MonitorEnter, OpCode.MonitorExit, OpCode.Astore1)]
    [DataRow("Ljava/lang/Object; Ljava/lang/Object;", OpCode.IfAcmpeq, OpCode.IfAcmpne)]
    [DataRow("Ljava/lang/Throwable;", OpCode.Athrow)]
    [DataRow("LBox;", OpCode.Areturn, OpCode.GetField)]
    [DataRow("LBox; I", OpCode.PutField)]
    [DataRow("LBox; Ljava/lang/String; I", OpCode.InvokeVirtual)]
    [DataRow("LShape; I I", OpCode.InvokeInterface)]
    [DataRow("I F J D Ljava/lang/String;", OpCode.InvokeStatic)]
    [DataRow("[I", OpCode.Arraylength)]
    [DataRow("[I I", OpCode.Iaload)]
    [DataRow("[J I", OpCode.Laload)]
    [DataRow("[F I", OpCode.Faload)]
    [DataRow("[D I", OpCode.Daload)]
    [DataRow("[LBox; I", OpCode.Aaload)]
    [DataRow("[B I", OpCode.Baload)]
    [DataRow("[Z I", OpCode.Baload)]
    [DataRow("[C I", OpCode.Caload)]
    [DataRow("[S I", OpCode.Saload)]
    [DataRow("[I I I", OpCode.Iastore)]
    [DataRow("[J I J", OpCode.Lastore)]
    [DataRow("[F I F", OpCode.Fastore)]
    [DataRow("[D I D", OpCode.Dastore)]
    [DataRow("[LBox; I Ljava/lang/Object;", OpCode.Aastore)]
    [DataRow("[B I I", OpCode.Bastore)]
    [DataRow("[Z I I", OpCode.Bastore)]
    [DataRow("[C I I", OpCode.Castore)]
    [DataRow("[S I I", OpCode.Sastore)]
    public void InstructionTakes(string operands, params OpCode[] opCodes)
    {
        var types = operands.Split(' ');
        foreach (var opCode in opCodes)
        {
            VerifyInstruction(opCode, types);

            FluentActions.Invoking(() => VerifyInstruction(opCode, types.Skip(1).ToArray()))
                .Should().Throw<BytecodeVerificationException>("{0} needs all operands", opCode);

            for (var i = 0; i < types.Length; i++)
            {
                foreach (var otherType in s_types.Where(t => !CanTake(opCode, types[i], t)))
                {
                    var otherTypes = types.ToArray();
                    otherTypes[i] = otherType;
                    FluentActions.Invoking(() => VerifyInstruction(opCode, otherTypes))
                        .Should().Throw<BytecodeVerificationException>("{0} can't take {1} for operand {2}", opCode, otherType, i).WithMessage("Bad type on operand stack: *");
                }
            }
        }
    }

    /// <summary>
    /// Gets whether an instruction can take a value of another type.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="type">The type that the instruction needs.</param>
    /// <param name="otherType"></param>
    /// <returns></returns>
    static bool CanTake(OpCode opCode, string type, string otherType) => type switch
    {
        // the analyzer treats an interface like java.lang.Object
        "Ljava/lang/Object;" or "LShape;" => otherType[0] is 'L' or '[',

        // an array of another type
        "[I" when opCode == OpCode.Arraylength => otherType[0] == '[',

        // the same instruction works with both
        "[Z" => otherType == "[B",

        _ => type == otherType,
    };

    /// <summary>
    /// Verifies a method that loads its parameters and executes an instruction.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="types">The descriptors of the parameters.</param>
    void VerifyInstruction(OpCode opCode, string[] types)
    {
        var returnType = opCode switch
        {
            OpCode.Ireturn => "I",
            OpCode.Lreturn => "J",
            OpCode.Freturn => "F",
            OpCode.Dreturn => "D",
            OpCode.Areturn => "LBox;",
            _ => "V",
        };

        Verify($"({string.Concat(types)}){returnType}", code =>
        {
            var index = 0;
            foreach (var type in types)
            {
                Load(code, type, index);
                index += type is "J" or "D" ? 2 : 1;
            }

            WriteInstruction(code, opCode);
            if (returnType == "V" && opCode != OpCode.Athrow)
                code.Return();
        });
    }

    /// <summary>
    /// Writes an instruction with any operand that it can have in the code.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="opCode"></param>
    void WriteInstruction(CodeBuilder code, OpCode opCode)
    {
        switch (opCode)
        {
            case OpCode.Newarray:
                code.Newarray((byte)ArrayComponentKind.Int);
                break;
            case OpCode.Anewarray:
                code.Anewarray(Class("Box"));
                break;
            case OpCode.Checkcast:
                code.Checkcast(Class("Box"));
                break;
            case OpCode.InstanceOf:
                code.InstanceOf(Class("Box"));
                break;
            case OpCode.GetField:
                code.GetField(Field("Box", "count", "I"));
                break;
            case OpCode.PutField:
                code.PutField(Field("Box", "count", "I"));
                break;
            case OpCode.InvokeVirtual:
                code.InvokeVirtual(Method("Box", "set", "(Ljava/lang/String;Z)V"));
                break;
            case OpCode.InvokeInterface:
                code.InvokeInterface(InterfaceMethod("Shape", "move", "(II)V"), 3, 0);
                break;
            case OpCode.InvokeStatic:
                code.InvokeStatic(Method("Lib", "use", "(IFJDLjava/lang/String;)V"));
                break;
            case >= OpCode.Ifeq and <= OpCode.IfAcmpne or OpCode.IfNull or OpCode.IfNonNull:
                var next = code.DefineLabel();
                var offset = code.Offset;

                code.OpCode(opCode).Label(next, false, offset);
                code.MarkLabel(next);
                break;
            default:
                code.OpCode(opCode);
                break;
        }
    }

    /// <summary>
    /// Writes the load of a local variable.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="type">The descriptor of the type that the instruction needs.</param>
    /// <param name="index"></param>
    /// <returns></returns>
    static CodeBuilder Load(CodeBuilder code, string type, int index) => type switch
    {
        "I" => code.LoadLocalInteger((ushort)index),
        "J" => code.LoadLocalLong((ushort)index),
        "F" => code.LoadLocalFloat((ushort)index),
        "D" => code.LoadLocalDouble((ushort)index),
        _ => code.LoadLocalReference((ushort)index),
    };

    #endregion

    #region Local variables

    /// <summary>
    /// A local variable can only be loaded by the instruction for its type.
    /// </summary>
    [TestMethod]
    public void LoadNeedsTypeOfLocalVariable()
    {
        foreach (var (type, index) in s_locals)
        {
            foreach (var (otherType, _) in s_locals)
            {
                var verify = () => VerifyLocals(code => Load(code, otherType, index));
                if (type == otherType)
                    verify.Should().NotThrow();
                else
                    verify.Should().Throw<BytecodeVerificationException>().WithMessage($"Bad local variable type: expected * in local variable {index}, found * (offset 0)");
            }
        }
    }

    /// <summary>
    /// iinc needs an int.
    /// </summary>
    [TestMethod]
    public void IncrementNeedsInt()
    {
        VerifyLocals(code => code.Iinc(0, 1));

        foreach (var (_, index) in s_locals.Skip(1))
            FluentActions.Invoking(() => VerifyLocals(code => code.Iinc((ushort)index, 1)))
                .Should().Throw<BytecodeVerificationException>().WithMessage($"Bad local variable type: expected int in local variable {index}, found * (offset 0)");
    }

    /// <summary>
    /// The second half of a long or a double can't be loaded, and neither can a local variable that has no value yet.
    /// </summary>
    [TestMethod]
    [DataRow(2)]
    [DataRow(5)]
    [DataRow(7)]
    [DataRow(9)]
    public void LoadOfUnusableLocalVariableFails(int index)
    {
        FluentActions.Invoking(() => VerifyLocals(code => code.LoadLocalInteger((ushort)index)))
            .Should().Throw<BytecodeVerificationException>().WithMessage($"Bad local variable type: expected int in local variable {index}, found top (offset 0)");
    }

    /// <summary>
    /// The method has 10 local variables.
    /// </summary>
    [TestMethod]
    [DataRow(10)]
    [DataRow(255)]
    [DataRow(300)]
    public void LoadOfMissingLocalVariableFails(int index)
    {
        FluentActions.Invoking(() => VerifyLocals(code => code.LoadLocalInteger((ushort)index)))
            .Should().Throw<BytecodeVerificationException>().WithMessage($"Illegal local variable number {index} (offset 0)");
    }

    /// <summary>
    /// A long needs two local variables, also at the end.
    /// </summary>
    [TestMethod]
    public void LongInLastLocalVariables()
    {
        VerifyLocals(code => code.Lload1().Lstore(8));

        FluentActions.Invoking(() => VerifyLocals(code => code.Lload1().Lstore(9)))
            .Should().Throw<BytecodeVerificationException>().WithMessage("Illegal local variable number 10 (offset 1)");
    }

    /// <summary>
    /// Verifies a method whose parameters are <see cref="s_locals"/>.
    /// </summary>
    /// <param name="writeCode"></param>
    void VerifyLocals(Func<CodeBuilder, CodeBuilder> writeCode) => Verify($"({string.Concat(s_locals.Select(i => i.Type))})V", code => writeCode(code).Return(), maxLocals: 10);

    #endregion

}
