using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Instruction combining, as compiler books call it: writes a few instructions of the Java code as one if .NET has something better for all
/// of them together. Only instructions are combined that are always executed one after the other and belong to the same line of the source. If
/// one of them throws, the stack trace has the right line. A condition that only decides between 0 and 1 can have several lines, because nothing in it
/// can throw.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The highest number of instructions that a pattern looks at.
    /// </summary>
    const int MaxPatternLength = 4;

    /// <summary>
    /// The index of the instruction whose merge point a pattern has made unnecessary, because no branch leads there any more.
    /// </summary>
    int? _removedMergePointIndex;

    /// <summary>
    /// Gets whether one of the patterns in <see cref="TryCombine"/> begins with an instruction. Most instructions begin none, so nothing has to be
    /// looked for there.
    /// </summary>
    /// <param name="opCode"></param>
    /// <returns></returns>
    static bool BeginsPattern(OpCode opCode) => opCode is OpCode.Baload or >= OpCode.Lcmp and <= OpCode.IfAcmpne or OpCode.IfNull or OpCode.IfNonNull or OpCode.InstanceOf or OpCode.InvokeVirtual or OpCode.InvokeSpecial;

    /// <summary>
    /// Finds the end of the instructions that may be combined with one: nothing leads between them, none of them has operands which have to be
    /// converted first, and all belong to the same line. If one of them throws, the stack trace must have its line.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    int FindCombineEnd(int index)
    {
        var next = index + 1;
        while (next < _rangeEnd && next < index + MaxPatternLength && _analysis[next].MergePointNumber == MergePoint.None && _analysis[next].ConversionCount == 0 && _code[next].Offset < _lines.EndOffset)
            next++;

        return next;
    }

    /// <summary>
    /// Writes the instructions from an index on, if they match a pattern.
    /// </summary>
    /// <remarks>
    /// <see cref="BeginsPattern"/> has to know the opcode of the first instruction of each pattern. Otherwise the pattern is never tried.
    /// </remarks>
    /// <param name="index"></param>
    /// <param name="end">The index after the last instruction that a pattern may look at.</param>
    /// <returns>How many instructions have been written, or 0 if there is no pattern for them.</returns>
    int TryCombine(int index, int end)
    {
        switch (_code.GetRange(index, end))
        {
            // bytes[i] & 255
            case [{ OpCode: OpCode.Baload }, { Int32Constant: byte.MaxValue }, { OpCode: OpCode.Iand }, ..]:
                _il.Emit(ILOpCode.Ldelem_u1);
                return 3;

            // bytes[i] & 255L
            case [{ OpCode: OpCode.Baload }, { OpCode: OpCode.I2l }, { Int64Constant: byte.MaxValue }, { OpCode: OpCode.Land }, ..]:
                _il.Emit(ILOpCode.Ldelem_u1);
                _il.Emit(ILOpCode.Conv_i8);
                return 4;

            // x < y, if x and y are of type long, float or double. The result of the comparison is only needed for the branch
            case [{ OpCode: >= OpCode.Lcmp and <= OpCode.Dcmpg } comparison, { OpCode: >= OpCode.Ifeq and <= OpCode.Ifle } branch, ..]:
                return 1 + CompileCondition(BranchCondition.FromComparison(comparison.OpCode, branch.OpCode), index + 1);

            // if (x instanceof C)
            case [{ OpCode: OpCode.InstanceOf } test, { OpCode: OpCode.Ifeq or OpCode.Ifne } branch, ..] when IsTestedByIsinst(GetClass(test)):
                _il.Emit(ILOpCode.Isinst, _context.GetClrType(GetClass(test)));
                return 1 + CompileCondition(branch.OpCode == OpCode.Ifeq ? BranchCondition.IsNull : BranchCondition.IsNull.Negated, index + 1);

            // all other conditional branches
            case [{ IsConditionalBranch: true } branch, ..]:
                return CompileCondition(BranchCondition.FromBranch(branch.OpCode), index);

            // throw new E(...)
            case [{ OpCode: OpCode.InvokeSpecial }, { OpCode: OpCode.Athrow }, ..]:
                CompileInvoke(index, isThrown: true);
                return 1;

            // (E)unsafe.getObjectVolatile(array, offset), if the array is of type E[]
            case [{ OpCode: OpCode.InvokeVirtual } call, { OpCode: OpCode.Checkcast } cast, ..] when IsIntrinsicResult(index, call, GetClass(cast)):
                CompileInstruction(index);
                return 2;

            case [{ OpCode: OpCode.InvokeVirtual } call, { OpCode: OpCode.Pop or OpCode.Ldc or OpCode.Aload }, ..] when IsGetClass(call):
                return TryCombineGetClass(index, end);

            default:
                return 0;
        }
    }

    /// <summary>
    /// Gets whether the result of an intrinsic method is certain to be of a class, although its signature doesn't say so.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="call"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsIntrinsicResult(int index, in JvmInstruction call, TJvmType type)
    {
        var method = _context.GetMethod(call.Method);
        if (_context.IsNil(method) || !_context.IsIntrinsic(method) || GetArguments(index) is not { } arguments)
            return false;

        var resultType = _context.GetIntrinsicResultType(method, arguments);
        return !_context.IsNil(resultType) && _context.IsAssignableTo(resultType, type);
    }

    #region Conditions

    /// <summary>
    /// Writes a condition with the branch that uses it. If the branch only decides whether 0 or 1 is pushed, the value is written without any
    /// branch.
    /// </summary>
    /// <param name="condition"></param>
    /// <param name="branch">The index of the branch.</param>
    /// <returns>How many instructions have been written, beginning with the branch.</returns>
    int CompileCondition(BranchCondition condition, int branch)
    {
        if (!PushesBoolean(branch))
        {
            BranchIf(condition, branch, _code[branch].BranchTarget);
            return 1;
        }

        // the first constant is the value if the branch isn't taken
        var isTrueIfTaken = _code[branch + 1].Int32Constant == 0;
        EmitValue(isTrueIfTaken ? condition : condition.Negated);

        var end = branch + 4;
        if (end < _rangeEnd && _code.GetIncomingBranchCount(end) == 1)
            _removedMergePointIndex = end;

        return 4;
    }

    /// <summary>
    /// Gets whether this follows, nothing else leads into it, and every value on the operand stack can still be used at the end:
    /// <code>
    ///        if... other
    ///        iconst 0 or 1
    ///        goto end
    /// other: iconst 1 or 0
    /// end:
    /// </code>
    /// </summary>
    /// <remarks>
    /// A value that can't be used any more has to leave the evaluation stack at a merge point. Without the branches the one in the middle is gone, and usually
    /// the one at the end, too.
    /// </remarks>
    /// <param name="branch">The index of the first instruction.</param>
    /// <returns></returns>
    bool PushesBoolean(int branch)
    {
        var (other, end) = (branch + 3, branch + 4);
        if (end > _rangeEnd || _code.GetRange(branch, end) is not [var condition, { Int32Constant: 0 or 1 } first, { OpCode: OpCode.Goto } skip, { Int32Constant: 0 or 1 } second])
            return false;

        if (first.Int32Constant == second.Int32Constant || condition.BranchTarget != other || skip.BranchTarget != end)
            return false;

        // this also covers the merge point before it, because a value that can't be used there can't be used at the end either
        if (_analysis.GetMergePoint(end).HasUnusableStackValue)
            return false;

        return _analysis[branch + 1].MergePointNumber == MergePoint.None && _analysis[branch + 2].MergePointNumber == MergePoint.None && _code.GetIncomingBranchCount(other) == 1;
    }

    #endregion

    #region getClass

    /// <summary>
    /// Gets whether an instruction calls java.lang.Object.getClass.
    /// </summary>
    /// <param name="call"></param>
    /// <returns></returns>
    bool IsGetClass(in JvmInstruction call)
    {
        var constant = call.Method;
        if (_context.GetConstantName(constant) != "getClass" || _context.GetConstantDescriptor(constant) != "()Ljava.lang.Class;")
            return false;

        var method = _context.GetMethod(constant);
        if (_context.IsNil(method) || !IsDeclaredByObject(method) || FindMethodError(call, method, out _) != null)
            return false;

        return !_hasReplacedMethods || _context.IsNil(_context.GetReplacement(_method, constant));
    }

    /// <summary>
    /// Writes a call of java.lang.Object.getClass with what follows it. To compare two classes, System.Object.GetType is enough, and much
    /// faster.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="end"></param>
    /// <returns></returns>
    int TryCombineGetClass(int index, int end)
    {
        switch (_code.GetRange(index, end))
        {
            // x.getClass(); Java compilers write this to throw an exception if x is null
            case [_, { OpCode: OpCode.Pop }, ..]:
                ConvertArguments(index, []);
                _il.Emit(ILOpCode.Dup);
                EmitThrowIfNull();
                CompileInstruction(index + 1);
                return 2;

            // x.getClass() == C.class
            case [_, { IsClassConstant: true } constant, { OpCode: OpCode.IfAcmpeq or OpCode.IfAcmpne }, ..] when HasOwnClrType(GetClass(constant)):
                CompileGetType(index);
                EmitClrType(GetClass(constant));
                CompileInstruction(index + 2);
                return 3;

            // x.getClass() == y.getClass()
            case [_, { OpCode: OpCode.Aload }, { OpCode: OpCode.InvokeVirtual } otherCall, { OpCode: OpCode.IfAcmpeq or OpCode.IfAcmpne }, ..]
                when IsGetClass(otherCall) && (IsIdentifiedByClrType(_analysis.GetIncomingStack(index).Top.Type) || IsIdentifiedByClrType(_analysis.GetIncomingStack(index + 2).Top.Type)):
                CompileGetType(index);
                CompileInstruction(index + 1);
                CompileGetType(index + 2);
                CompileInstruction(index + 3);
                return 4;

            default:
                return 0;
        }
    }

    /// <summary>
    /// Writes the call of System.Object.GetType instead of getClass.
    /// </summary>
    /// <param name="index"></param>
    void CompileGetType(int index)
    {
        ConvertArguments(index, []);
        _il.Emit(ILOpCode.Callvirt, _context.GetHelperMethod(HelperMethod.ObjectGetType));
    }

    #endregion

}
