using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Returns.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// What is executed directly before a return.
    /// </summary>
    enum LastInstruction
    {

        /// <summary>
        /// No call.
        /// </summary>
        Other,

        /// <summary>
        /// The call of a method.
        /// </summary>
        Call,

        /// <summary>
        /// The creation of an object, which calls the constructor. The JIT never makes a tail call of it.
        /// </summary>
        ObjectCreation,

    }

    /// <summary>
    /// The place where the method returns if it does so from inside of a try block.
    /// </summary>
    TLabel _returnLabel = default!;

    /// <summary>
    /// Whether there is a <see cref="_returnLabel"/>.
    /// </summary>
    bool _hasReturnLabel;

    /// <summary>
    /// The CIL variable with the result, if the method returns from inside of a try block.
    /// </summary>
    CilVariable _returnVariable;

    /// <summary>
    /// Writes a return.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="hasValue"></param>
    void CompileReturn(int index, bool hasValue)
    {
        KeepThisAlive(index);

        if (!LocksClass && !_layout.Blocks.IsInTryBlock(index))
        {
            DropStack(_analysis.GetOutgoingStack(index), hasValue);
            EmitReturn(hasValue, FindLastInstruction(index, hasValue));
            return;
        }

        // a try block can't be left with ret
        if (!_hasReturnLabel)
        {
            _hasReturnLabel = true;
            _returnLabel = _il.DefineLabel();
            _returnVariable = hasValue ? AddReturnVariable() : CilVariable.None;
        }

        if (hasValue)
            EmitStore(_returnVariable);

        _il.Emit(ILOpCode.Leave, _returnLabel);
    }

    /// <summary>
    /// Adds a CIL variable for the result of the method.
    /// </summary>
    /// <returns></returns>
    CilVariable AddReturnVariable() => _variables.AddWithValue(new(VariableOriginKind.ReturnValue), _types.GetVerificationType(_returnType));

    /// <summary>
    /// Writes the place where the method returns from inside of all try blocks.
    /// </summary>
    void EmitSharedReturn()
    {
        var hasValue = _returnVariable != CilVariable.None;
        _il.MarkLabel(_returnLabel);
        if (hasValue)
            EmitLoad(_returnVariable);

        EmitReturn(hasValue, LastInstruction.Other);
    }

    /// <summary>
    /// Drops what is left on the stack at a return. Java doesn't care about it, but .NET does.
    /// </summary>
    /// <param name="stack">The operand stack without the result.</param>
    /// <param name="hasValue">Whether the result is on top of it.</param>
    void DropStack(OperandStack<TJvmType> stack, bool hasValue)
    {
        var count = CountOnEvaluationStack(stack);
        if (count == 0)
            return;

        var variable = hasValue ? AddReturnVariable() : CilVariable.None;
        if (hasValue)
            EmitStore(variable);

        for (; count > 0; count--)
            _il.Emit(ILOpCode.Pop);

        if (hasValue)
            EmitLoad(variable);
    }

    /// <summary>
    /// Writes the end of the .NET method.
    /// </summary>
    /// <remarks>
    /// If a call is the last thing that is executed, the JIT can remove this method from stack traces in two ways: it replaces the call and ret
    /// by a jump, which is called a tail call, or it inlines the method into its callers. Most instructions between the two prevent the first,
    /// but the JIT of .NET Framework overlooks a nop and a pop of the result. Leave also prevents the second up to .NET 9. But it empties the
    /// stack, so it can only be used if there is no result.
    /// </remarks>
    /// <param name="hasValue"></param>
    /// <param name="last">What is executed directly before the return.</param>
    void EmitReturn(bool hasValue, LastInstruction last)
    {
        if (hasValue)
            EmitConversionToSignature(_il, _returnType);

        if (last != LastInstruction.Other && !hasValue)
        {
            _il.EmitClearStack();
        }
        else if (last == LastInstruction.Call)
        {
            // leave would drop the result, so only the tail call can be prevented. The JIT of .NET Framework overlooks a nop, but not a value that
            // is pushed and popped
            if (_system.IgnoresNopBeforeReturn)
            {
                _il.Emit(ILOpCode.Ldnull);
                _il.Emit(ILOpCode.Pop);
            }
            else
            {
                _il.Emit(ILOpCode.Nop);
            }
        }

        _il.Emit(ILOpCode.Ret);
    }

    /// <summary>
    /// Finds out whether a call is executed directly before a return. Then nothing else may be done between the two.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="hasValue"></param>
    /// <returns></returns>
    LastInstruction FindLastInstruction(int index, bool hasValue)
    {
        if (hasValue && NeedsConversionToSignature(_returnType))
            return LastInstruction.Other;

        for (var i = index - 1; i >= _rangeStart; i--)
            if (_analysis[i].IsReachable && !IsIgnoredBeforeReturn(i, hasValue))
                return ClassifyLastInstruction(i);

        return LastInstruction.Other;
    }

    /// <summary>
    /// Gets whether an instruction between a call and a return doesn't keep the JIT from removing the method from stack traces.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="hasValue"></param>
    /// <returns></returns>
    bool IsIgnoredBeforeReturn(int index, bool hasValue)
    {
        ref readonly var instruction = ref _code[index];

        // nothing is written for these
        var isBranchToNext = instruction.IsBranch && IsNext(index, instruction.BranchTarget);
        if (instruction.OpCode == OpCode.Nop || instruction.OpCode == OpCode.Goto && isBranchToNext)
            return true;

        if (instruction.OpCode == OpCode.Iinc)
            return _variables.GetLoadCount(_analysis[index].Variable) == 0;

        // These only drop values. With a result, that already prevents a tail call, unless the JIT ignores it. Without one, the callers can still
        // inline the method, so EmitReturn has to know about the call.
        var isDrop = isBranchToNext || instruction.OpCode is OpCode.Pop or OpCode.Pop2 or >= OpCode.Istore and <= OpCode.Astore;
        return isDrop && (!hasValue || _system.IgnoresNopBeforeReturn);
    }

    /// <summary>
    /// Finds out whether the code for an instruction ends with a call. Where the code only throws an error, it doesn't matter.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    LastInstruction ClassifyLastInstruction(int index)
    {
        ref readonly var instruction = ref _code[index];
        var endsWithCall = instruction.OpCode switch
        {
            OpCode.InvokeDynamic => !IsResultConverted(_classFile.GetInvokeDynamic(new((ushort)instruction.ConstantIndex)).GetRetType()),
            >= OpCode.InvokeVirtual and <= OpCode.InvokeInterface => !IsResultConverted(_classFile.GetMethodref(instruction.ConstantIndex).GetRetType()!),
            >= OpCode.GetStatic and <= OpCode.PutField => FieldAccessEndsWithCall(instruction),
            OpCode.Ldc => !instruction.IsNumericConstant && !IsString(instruction),
            OpCode.Checkcast => CastEndsWithCall(GetClass(instruction)),
            OpCode.Anewarray => _system.IsUnloadable(GetClass(instruction)) || _system.IsGhost(GetClass(instruction)) || _system.IsGhostArray(GetClass(instruction)),
            OpCode.Multianewarray => _system.IsUnloadable(GetClass(instruction)),
            OpCode.InstanceOf => !IsTestedByIsinst(GetClass(instruction)),
            OpCode.Aaload => HasUnloadableComponents(_analysis.GetIncomingStack(index)[1].Type),
            OpCode.Aastore => HasUnloadableComponents(_analysis.GetIncomingStack(index)[2].Type),
            OpCode.MonitorEnter or OpCode.MonitorExit => true,
            _ => false,
        };

        if (!endsWithCall)
            return LastInstruction.Other;

        return CallsConstructor(index) ? LastInstruction.ObjectCreation : LastInstruction.Call;
    }

    /// <summary>
    /// Gets whether an instruction becomes a newobj. There are two other ways to create an object, which both call an ordinary method.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool CallsConstructor(int index)
    {
        if (_code[index].OpCode != OpCode.InvokeSpecial)
            return false;

        // .NET creates a String by calling a method
        var constant = _classFile.GetMethodref(_code[index].ConstantIndex);
        return CreatesObject(index, constant) && !IsBoundDynamically(constant, constant.GetMethod()) && !_system.IsRemapped(constant.GetClassType()!);
    }

    /// <summary>
    /// Gets whether the access to a field ends with the call of a method. The memory barrier after a volatile store doesn't count, because it isn't
    /// missed in a stack trace.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    bool FieldAccessEndsWithCall(in JvmInstruction instruction)
    {
        var constant = _classFile.GetFieldref((ushort)instruction.ConstantIndex);
        var isLoad = !IsStore(instruction.OpCode);
        if (isLoad && NeedsConversionFromSignature(constant.GetFieldType()!))
            return false;

        return IsBoundDynamically(constant) || _system.GetFieldAccessKind(constant.GetField()!) == FieldAccessKind.Method;
    }

}
