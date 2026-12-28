using IKVM.ByteCode;

using static IKVM.CoreLib.CodeAnalysis.OperandKind;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The operands and the result of an instruction that always has the same ones (JVMS 6.5).
/// </summary>
/// <param name="OpCode"></param>
/// <param name="Operands">What the instruction pops. The last one is on top of the stack.</param>
/// <param name="Result">The kind of what it pushes, or <see cref="JvmTypeKind.Top"/> if it pushes nothing.</param>
sealed record class InstructionSignature(OpCode OpCode, OperandKind[] Operands, JvmTypeKind Result)
{

    const JvmTypeKind NoResult = JvmTypeKind.Top;

    static readonly InstructionSignature?[] s_byOpCode = CreateTable(
        new(OpCode.Nop, [], NoResult),
        new(OpCode.AconstNull, [], JvmTypeKind.Null),

        new(OpCode.Iaload, [IntArray, Int], JvmTypeKind.Int),
        new(OpCode.Laload, [LongArray, Int], JvmTypeKind.Long),
        new(OpCode.Faload, [FloatArray, Int], JvmTypeKind.Float),
        new(OpCode.Daload, [DoubleArray, Int], JvmTypeKind.Double),
        new(OpCode.Caload, [CharArray, Int], JvmTypeKind.Int),
        new(OpCode.Saload, [ShortArray, Int], JvmTypeKind.Int),
        new(OpCode.Iastore, [IntArray, Int, Int], NoResult),
        new(OpCode.Lastore, [LongArray, Int, Long], NoResult),
        new(OpCode.Fastore, [FloatArray, Int, Float], NoResult),
        new(OpCode.Dastore, [DoubleArray, Int, Double], NoResult),
        new(OpCode.Aastore, [ReferenceArray, Int, Object], NoResult),
        new(OpCode.Castore, [CharArray, Int, Int], NoResult),
        new(OpCode.Sastore, [ShortArray, Int, Int], NoResult),
        new(OpCode.Arraylength, [AnyArray], JvmTypeKind.Int),

        new(OpCode.Iadd, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Ladd, [Long, Long], JvmTypeKind.Long),
        new(OpCode.Fadd, [Float, Float], JvmTypeKind.Float),
        new(OpCode.Dadd, [Double, Double], JvmTypeKind.Double),
        new(OpCode.Isub, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Lsub, [Long, Long], JvmTypeKind.Long),
        new(OpCode.Fsub, [Float, Float], JvmTypeKind.Float),
        new(OpCode.Dsub, [Double, Double], JvmTypeKind.Double),
        new(OpCode.Imul, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Lmul, [Long, Long], JvmTypeKind.Long),
        new(OpCode.Fmul, [Float, Float], JvmTypeKind.Float),
        new(OpCode.Dmul, [Double, Double], JvmTypeKind.Double),
        new(OpCode.Idiv, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Ldiv, [Long, Long], JvmTypeKind.Long),
        new(OpCode.Fdiv, [Float, Float], JvmTypeKind.Float),
        new(OpCode.Ddiv, [Double, Double], JvmTypeKind.Double),
        new(OpCode.Irem, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Lrem, [Long, Long], JvmTypeKind.Long),
        new(OpCode.Frem, [Float, Float], JvmTypeKind.Float),
        new(OpCode.Drem, [Double, Double], JvmTypeKind.Double),
        new(OpCode.Ineg, [Int], JvmTypeKind.Int),
        new(OpCode.Lneg, [Long], JvmTypeKind.Long),
        new(OpCode.Fneg, [Float], JvmTypeKind.Float),
        new(OpCode.Dneg, [Double], JvmTypeKind.Double),

        new(OpCode.Ishl, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Lshl, [Long, Int], JvmTypeKind.Long),
        new(OpCode.Ishr, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Lshr, [Long, Int], JvmTypeKind.Long),
        new(OpCode.Iushr, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Lushr, [Long, Int], JvmTypeKind.Long),
        new(OpCode.Iand, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Land, [Long, Long], JvmTypeKind.Long),
        new(OpCode.Ior, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Lor, [Long, Long], JvmTypeKind.Long),
        new(OpCode.Ixor, [Int, Int], JvmTypeKind.Int),
        new(OpCode.Lxor, [Long, Long], JvmTypeKind.Long),

        new(OpCode.I2l, [Int], JvmTypeKind.Long),
        new(OpCode.I2f, [Int], JvmTypeKind.Float),
        new(OpCode.I2d, [Int], JvmTypeKind.Double),
        new(OpCode.L2i, [Long], JvmTypeKind.Int),
        new(OpCode.L2f, [Long], JvmTypeKind.Float),
        new(OpCode.L2d, [Long], JvmTypeKind.Double),
        new(OpCode.F2i, [Float], JvmTypeKind.Int),
        new(OpCode.F2l, [Float], JvmTypeKind.Long),
        new(OpCode.F2d, [Float], JvmTypeKind.Double),
        new(OpCode.D2i, [Double], JvmTypeKind.Int),
        new(OpCode.D2l, [Double], JvmTypeKind.Long),
        new(OpCode.D2f, [Double], JvmTypeKind.Float),
        new(OpCode.I2b, [Int], JvmTypeKind.Int),
        new(OpCode.I2c, [Int], JvmTypeKind.Int),
        new(OpCode.I2s, [Int], JvmTypeKind.Int),

        new(OpCode.Lcmp, [Long, Long], JvmTypeKind.Int),
        new(OpCode.Fcmpl, [Float, Float], JvmTypeKind.Int),
        new(OpCode.Fcmpg, [Float, Float], JvmTypeKind.Int),
        new(OpCode.Dcmpl, [Double, Double], JvmTypeKind.Int),
        new(OpCode.Dcmpg, [Double, Double], JvmTypeKind.Int),

        new(OpCode.Ifeq, [Int], NoResult),
        new(OpCode.Ifne, [Int], NoResult),
        new(OpCode.Iflt, [Int], NoResult),
        new(OpCode.Ifge, [Int], NoResult),
        new(OpCode.Ifgt, [Int], NoResult),
        new(OpCode.Ifle, [Int], NoResult),
        new(OpCode.IfIcmpeq, [Int, Int], NoResult),
        new(OpCode.IfIcmpne, [Int, Int], NoResult),
        new(OpCode.IfIcmplt, [Int, Int], NoResult),
        new(OpCode.IfIcmpge, [Int, Int], NoResult),
        new(OpCode.IfIcmpgt, [Int, Int], NoResult),
        new(OpCode.IfIcmple, [Int, Int], NoResult),
        new(OpCode.IfAcmpeq, [Object, Object], NoResult),
        new(OpCode.IfAcmpne, [Object, Object], NoResult),
        new(OpCode.IfNull, [Object], NoResult),
        new(OpCode.IfNonNull, [Object], NoResult),
        new(OpCode.Goto, [], NoResult),
        new(OpCode.LookupSwitch, [Int], NoResult),

        new(OpCode.InstanceOf, [Object], JvmTypeKind.Boolean));

    /// <summary>
    /// Gets the signature of an instruction, or <c>null</c> if its operands or its result depend on more than the opcode: on a constant,
    /// on a local variable, or on what is on the stack. athrow and the two monitor instructions have none either, because no
    /// <see cref="OperandKind"/> describes what they pop.
    /// </summary>
    /// <param name="opCode"></param>
    /// <returns></returns>
    public static InstructionSignature? Find(OpCode opCode) => s_byOpCode[(int)opCode];

    /// <summary>
    /// Creates the table in which <see cref="Find"/> looks an opcode up.
    /// </summary>
    /// <param name="signatures"></param>
    /// <returns></returns>
    static InstructionSignature?[] CreateTable(params InstructionSignature[] signatures)
    {
        var table = new InstructionSignature?[byte.MaxValue + 1];
        foreach (var signature in signatures)
            table[(int)signature.OpCode] = signature;

        return table;
    }

}
