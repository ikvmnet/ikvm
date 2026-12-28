using System;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Numbers: constants, arithmetic, conversions and comparisons. .NET computes like Java, except for a few details.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The bits of the shift distance that count if an int is shifted (JLS 15.19).
    /// </summary>
    const int Int32ShiftMask = 31;

    /// <summary>
    /// The bits of the shift distance that count if a long is shifted.
    /// </summary>
    const int Int64ShiftMask = 63;

    /// <summary>
    /// Writes the load of a constant number.
    /// </summary>
    /// <param name="instruction">The instruction of the Java code that does the same.</param>
    void EmitNumber(in JvmInstruction instruction)
    {
        switch (instruction.ConstantKind)
        {
            case ConstantKind.Integer:
                _il.EmitLdc_I4(instruction.Int32Constant!.Value);
                break;
            case ConstantKind.Long:
                _il.EmitLdc_I8(instruction.Int64Constant!.Value);
                break;
            case ConstantKind.Float:
                _il.EmitLdc_R4(BitConverter.ToSingle(BitConverter.GetBytes(instruction.SingleConstantBits), 0));
                break;
            case ConstantKind.Double:
                _il.EmitLdc_R8(BitConverter.Int64BitsToDouble(instruction.DoubleConstantBits));
                break;
        }
    }

    /// <summary>
    /// Writes an arithmetic or logical instruction.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="operand">The topmost operand.</param>
    void CompileArithmetic(OpCode opCode, in OperandStackEntry<TJvmType> operand)
    {
        switch (opCode)
        {
            case OpCode.Iadd or OpCode.Ladd or OpCode.Fadd or OpCode.Dadd:
                _il.Emit(ILOpCode.Add);
                break;
            case OpCode.Isub or OpCode.Lsub or OpCode.Fsub or OpCode.Dsub:
                _il.Emit(ILOpCode.Sub);
                break;
            case OpCode.Imul or OpCode.Lmul or OpCode.Fmul or OpCode.Dmul:
                _il.Emit(ILOpCode.Mul);
                break;
            case OpCode.Idiv or OpCode.Ldiv when !IsHarmlessDivisor(operand):
                _il.EmitDivide(isInt64: opCode == OpCode.Ldiv);
                break;
            case OpCode.Irem or OpCode.Lrem when !IsHarmlessDivisor(operand):
                _il.EmitRemainder(isInt64: opCode == OpCode.Lrem);
                break;
            case OpCode.Idiv or OpCode.Ldiv or OpCode.Fdiv or OpCode.Ddiv:
                _il.Emit(ILOpCode.Div);
                break;
            case OpCode.Irem or OpCode.Lrem or OpCode.Frem or OpCode.Drem:
                _il.Emit(ILOpCode.Rem);
                break;
            case OpCode.Ineg or OpCode.Lneg or OpCode.Fneg or OpCode.Dneg:
                _il.Emit(ILOpCode.Neg);
                break;
            case OpCode.Ishl:
                CompileShift(operand, ILOpCode.Shl, Int32ShiftMask);
                break;
            case OpCode.Lshl:
                CompileShift(operand, ILOpCode.Shl, Int64ShiftMask);
                break;
            case OpCode.Ishr:
                CompileShift(operand, ILOpCode.Shr, Int32ShiftMask);
                break;
            case OpCode.Lshr:
                CompileShift(operand, ILOpCode.Shr, Int64ShiftMask);
                break;
            case OpCode.Iushr:
                CompileShift(operand, ILOpCode.Shr_un, Int32ShiftMask);
                break;
            case OpCode.Lushr:
                CompileShift(operand, ILOpCode.Shr_un, Int64ShiftMask);
                break;
            case OpCode.Iand or OpCode.Land:
                _il.Emit(ILOpCode.And);
                break;
            case OpCode.Ior or OpCode.Lor:
                _il.Emit(ILOpCode.Or);
                break;
            case OpCode.Ixor or OpCode.Lxor:
                _il.Emit(ILOpCode.Xor);
                break;
        }

        if (opCode is >= OpCode.Iadd and <= OpCode.Drem)
            Round(operand.Type);
    }

    /// <summary>
    /// Gets whether a divisor is a constant with which .NET divides like Java. With -1 it doesn't always, and the JIT of .NET Framework
    /// sometimes forgets that a constant 0 has to throw.
    /// </summary>
    /// <param name="divisor"></param>
    /// <returns></returns>
    bool IsHarmlessDivisor(in OperandStackEntry<TJvmType> divisor) => GetProducer(divisor) is { Int32Constant: not (null or 0 or -1) } or { Int64Constant: not (null or 0 or -1) };

    /// <summary>
    /// Writes a shift. In .NET the result is undefined if the distance is too large (ECMA-335 III.3.58).
    /// </summary>
    /// <param name="distance"></param>
    /// <param name="opCode"></param>
    /// <param name="mask">The bits of the distance that count in Java.</param>
    void CompileShift(in OperandStackEntry<TJvmType> distance, ILOpCode opCode, int mask)
    {
        var isInRange = GetProducer(distance) is { Int32Constant: >= 0 and var constant } && constant <= mask;
        if (!isInRange)
        {
            _il.EmitLdc_I4(mask);
            _il.Emit(ILOpCode.And);
        }

        _il.Emit(opCode);
    }

    /// <summary>
    /// Rounds a result if the JIT computes with more precision than the type has.
    /// </summary>
    /// <param name="type"></param>
    void Round(VerificationType<TJvmType> type)
    {
        if (!_system.UsesExtendedPrecision)
            return;

        if (_types.GetKind(type) == JvmTypeKind.Float)
            _il.Emit(ILOpCode.Conv_r4);
        else if (_types.GetKind(type) == JvmTypeKind.Double)
            _il.Emit(ILOpCode.Conv_r8);
    }

    /// <summary>
    /// Writes the conversion of a number to another type. .NET leaves open what a floating-point number becomes that is too large for an integer
    /// (ECMA-335 III.3.27), and some of its JITs round a long twice on its way to a float.
    /// </summary>
    /// <param name="opCode"></param>
    void CompileConversion(OpCode opCode)
    {
        switch (opCode)
        {
            case OpCode.I2l:
                _il.Emit(ILOpCode.Conv_i8);
                break;
            case OpCode.I2f or OpCode.D2f:
                _il.Emit(ILOpCode.Conv_r4);
                break;
            case OpCode.I2d or OpCode.L2d or OpCode.F2d:
                _il.Emit(ILOpCode.Conv_r8);
                break;
            case OpCode.L2i:
                _il.Emit(ILOpCode.Conv_i4);
                break;
            case OpCode.L2f:
                EmitCall(HelperMethod.L2f);
                break;
            case OpCode.F2i:
                EmitCall(HelperMethod.F2i);
                break;
            case OpCode.F2l:
                EmitCall(HelperMethod.F2l);
                break;
            case OpCode.D2i:
                EmitCall(HelperMethod.D2i);
                break;
            case OpCode.D2l:
                EmitCall(HelperMethod.D2l);
                break;
            case OpCode.I2b:
                _il.Emit(ILOpCode.Conv_i1);
                break;
            case OpCode.I2c:
                _il.Emit(ILOpCode.Conv_u2);
                break;
            case OpCode.I2s:
                _il.Emit(ILOpCode.Conv_i2);
                break;
        }
    }

    /// <summary>
    /// Writes a comparison whose result is a number.
    /// </summary>
    /// <param name="opCode"></param>
    void CompileComparison(OpCode opCode)
    {
        var (kind, valueForNaN) = opCode switch
        {
            OpCode.Lcmp => (JvmTypeKind.Long, 0),
            OpCode.Fcmpl => (JvmTypeKind.Float, -1),
            OpCode.Fcmpg => (JvmTypeKind.Float, 1),
            OpCode.Dcmpl => (JvmTypeKind.Double, -1),
            _ => (JvmTypeKind.Double, 1),
        };

        // both are loaded twice, and the second one is on top
        var type = _types.GetType(kind);
        var second = GetLocal(new(VariableOriginKind.ComparedNumber, 1), type);
        var first = GetLocal(new(VariableOriginKind.ComparedNumber, 0), type);
        _il.Emit(ILOpCode.Stloc, second);
        _il.Emit(ILOpCode.Stloc, first);
        _il.EmitCompare(first, second, valueForNaN);
    }

}
