using System;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Returns. If a call is the last thing that a method executes, the JIT can remove the method from stack traces: by a tail call, or by inlining it into
/// its callers. Java's stack traces have to contain it. So most of this file finds out whether a call stands directly before a return, and
/// <see cref="EmitReturn"/> prevents both.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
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
    /// Whether the method has a result, which is in the local variable of <see cref="GetReturnLocal"/> at the <see cref="_returnLabel"/>.
    /// </summary>
    bool _hasReturnValue;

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
            _hasReturnValue = hasValue;
        }

        if (hasValue)
            _il.Emit(ILOpCode.Stloc, GetReturnLocal());

        _il.Emit(ILOpCode.Leave, _returnLabel);
    }

    /// <summary>
    /// Gets the local variable for the result of the method.
    /// </summary>
    /// <returns></returns>
    TLocal GetReturnLocal() => GetLocal(new(VariableOriginKind.ReturnValue), _types.GetVerificationType(_returnType));

    /// <summary>
    /// Writes the place where the method returns from inside of all try blocks.
    /// </summary>
    void EmitSharedReturn()
    {
        _il.MarkLabel(_returnLabel);
        if (_hasReturnValue)
            _il.Emit(ILOpCode.Ldloc, GetReturnLocal());

        EmitReturn(_hasReturnValue, LastInstruction.Other);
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

        if (hasValue)
            _il.Emit(ILOpCode.Stloc, GetReturnLocal());

        for (; count > 0; count--)
            _il.Emit(ILOpCode.Pop);

        if (hasValue)
            _il.Emit(ILOpCode.Ldloc, GetReturnLocal());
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
            if (_context.IgnoresNopBeforeReturn)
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

        // In the Java code an exception handler can stand between the call and the return. Then they are in two ranges, although nothing stands between
        // them in the CIL, because the handler is written elsewhere.
        for (var item = _layoutIndex; item >= 0 && _layout.Items[item] is { Kind: LayoutItemKind.Instructions } range; item--)
            for (var i = Math.Min(index, range.End) - 1; i >= range.Start; i--)
                if (_analysis[i].IsReachable && !IsIgnoredBeforeReturn(i, item, hasValue))
                    return ClassifyLastInstruction(i);

        return LastInstruction.Other;
    }

    /// <summary>
    /// Gets whether an instruction between a call and a return doesn't keep the JIT from removing the method from stack traces.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="item">The index of the layout item that the instruction belongs to.</param>
    /// <param name="hasValue"></param>
    /// <returns></returns>
    bool IsIgnoredBeforeReturn(int index, int item, bool hasValue)
    {
        ref readonly var instruction = ref _code[index];

        // nothing is written for these
        var isBranchToNext = instruction.IsBranch && IsNext(index, instruction.BranchTarget, item);
        if (instruction.OpCode == OpCode.Nop || instruction.OpCode == OpCode.Goto && isBranchToNext)
            return true;

        // Usually nothing is written for these two either. If it is, the call isn't the last instruction, and the leave that prevents a tail call does no harm.
        if (CanBeUselessNull(index) || index > 0 && CanBeUselessNull(index - 1))
            return true;

        if (instruction.OpCode == OpCode.Iinc)
            return _analysis.GetLoadCount(_analysis[index].Variable) == 0;

        // These only drop values. With a result, that already prevents a tail call, unless the JIT ignores it. Without one, the callers can still
        // inline the method, so EmitReturn has to know about the call.
        var isDrop = isBranchToNext || instruction.OpCode is OpCode.Pop or OpCode.Pop2 or >= OpCode.Istore and <= OpCode.Astore;
        return isDrop && (!hasValue || _context.IgnoresNopBeforeReturn);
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
            >= OpCode.InvokeVirtual and <= OpCode.InvokeDynamic => !IsResultConverted(_context.GetReturnType(instruction.Constant)),
            >= OpCode.GetStatic and <= OpCode.PutField => FieldAccessEndsWithCall(instruction),
            OpCode.Ldc => !instruction.IsNumericConstant && !IsString(instruction),
            OpCode.Checkcast => CastEndsWithCall(GetClass(instruction)),
            OpCode.Anewarray => _context.IsUnloadable(GetClass(instruction)) || _context.IsGhost(GetClass(instruction)) || _context.IsGhostArray(GetClass(instruction)),
            OpCode.Multianewarray => _context.IsUnloadable(GetClass(instruction)),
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
        if (_code[index].OpCode != OpCode.InvokeSpecial || !CreatesObject(index))
            return false;

        // .NET creates a String by calling a method
        var type = _context.GetClass(_code[index].Method);
        var constructor = _context.GetMethod(_code[index].Method);
        return !_context.IsNil(constructor) && !IsBoundDynamically(type, constructor) && !_context.IsRemapped(type);
    }

    /// <summary>
    /// Gets whether the access to a field ends with the call of a method. The memory barrier after a volatile store doesn't count, because it isn't
    /// missed in a stack trace.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    bool FieldAccessEndsWithCall(in JvmInstruction instruction)
    {
        if (!instruction.StoresField && NeedsConversionFromSignature(_context.GetFieldType(instruction.Field)))
            return false;

        var field = GetDirectField(instruction.Field);
        return _context.IsNil(field) || _context.GetFieldAccessKind(field) == FieldAccessKind.Method;
    }

}
