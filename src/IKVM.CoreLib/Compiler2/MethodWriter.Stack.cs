using System;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// The operand stack: moves values between the evaluation stack and CIL variables. In compiler books this is called spilling and reloading.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// 1 in a fault handler whose Java code keeps the exception on the operand stack, otherwise 0. .NET doesn't give a fault handler the
    /// exception, so the lowest value of the operand stack isn't on the evaluation stack there.
    /// </summary>
    int _omittedExceptionCount;

    /// <summary>
    /// Gets how many values of an operand stack are on the evaluation stack.
    /// </summary>
    /// <param name="stack"></param>
    /// <returns></returns>
    int CountOnEvaluationStack(OperandStack<TJvmType> stack)
    {
        var count = -_omittedExceptionCount;
        foreach (var entry in stack)
            if (entry.Type.IsOnEvaluationStack)
                count++;

        return count;
    }

    #region Single values

    /// <summary>
    /// Pops the topmost value of the operand stack into a CIL variable. Nothing is written if the value only exists for the analyzer.
    /// </summary>
    /// <param name="type">The type of the value.</param>
    /// <param name="variable">The variable, or <see cref="CilVariable.None"/> if the value isn't needed any more.</param>
    void PopInto(VerificationType<TJvmType> type, CilVariable variable)
    {
        if (!type.IsOnEvaluationStack)
            return;

        if (variable != CilVariable.None && type.IsStoredInVariable)
            EmitStore(variable);
        else
            _il.Emit(ILOpCode.Pop);
    }

    /// <summary>
    /// Pushes a value that <see cref="PopInto"/> has popped, or something that is the same.
    /// </summary>
    /// <param name="type">The type of the value.</param>
    /// <param name="variable"></param>
    void PushFrom(VerificationType<TJvmType> type, CilVariable variable)
    {
        if (TryPushWithoutVariable(type))
            return;

        // If nothing but null is ever stored in the variable, null is a constant. The type of the value doesn't always say so, because a stack map frame has
        // the type that the variable was declared with. It matters for a store in an array that is null as well: if the JIT of .NET Framework only finds
        // out later that the value is null, its code ends the process with an AccessViolationException.
        if (type.IsObject && _analysis.GetVariable(variable).Type.Kind == JvmTypeKind.Null)
            _il.Emit(ILOpCode.Ldnull);
        else
            EmitLoad(variable);
    }

    /// <summary>
    /// Pushes a value again if its type already says what it is: null, or the object that a constructor is executed on. For a value that isn't on
    /// the evaluation stack there is nothing to push.
    /// </summary>
    /// <param name="type">The type of the value.</param>
    /// <returns><c>false</c> if the value has to be loaded from a variable.</returns>
    bool TryPushWithoutVariable(VerificationType<TJvmType> type)
    {
        if (type.Kind == JvmTypeKind.Null)
            _il.Emit(ILOpCode.Ldnull);
        else if (type.Kind == JvmTypeKind.UninitializedThis)
            _il.EmitLdarg(0);
        else
            return !type.IsOnEvaluationStack;

        return true;
    }

    #endregion

    #region Several values

    /// <summary>
    /// What <see cref="GetEntries"/> has returned last.
    /// </summary>
    readonly ArrayBuilder<OperandStackEntry<TJvmType>> _entries = new();

    /// <summary>
    /// Gets the topmost values of the operand stack, beginning with the topmost one. The stack is a linked list, so this is much faster than to
    /// get one after the other by its index.
    /// </summary>
    /// <param name="stack"></param>
    /// <param name="count"></param>
    /// <returns>The values. They are only valid until the next call.</returns>
    ReadOnlySpan<OperandStackEntry<TJvmType>> GetEntries(OperandStack<TJvmType> stack, int count)
    {
        _entries.Clear();
        foreach (var entry in stack)
        {
            if (_entries.Count == count)
                break;

            _entries.Add(entry);
        }

        return _entries.AsSpan();
    }

    /// <summary>
    /// Pops the topmost values into local variables. A value that can be repeated isn't stored.
    /// </summary>
    /// <param name="stack">The operand stack with the values.</param>
    /// <param name="count">How many values are popped.</param>
    /// <returns>The values that have been popped, beginning with the topmost one. They are only valid until the next call.</returns>
    ReadOnlySpan<OperandStackEntry<TJvmType>> Spill(OperandStack<TJvmType> stack, int count)
    {
        var entries = GetEntries(stack, count);
        foreach (var entry in entries)
            if (entry.Type.IsStoredInVariable && !CanBeRepeated(entry))
                _il.Emit(ILOpCode.Stloc, GetLocal(entry));
            else if (entry.Type.IsOnEvaluationStack)
                _il.Emit(ILOpCode.Pop);

        return entries;
    }

    /// <summary>
    /// Pushes a value again that <see cref="Spill"/> has popped.
    /// </summary>
    /// <param name="entry"></param>
    void Reload(in OperandStackEntry<TJvmType> entry)
    {
        if (IsThis(entry))
            EmitLoad(CilVariable.FromParameter(0));
        else if (_analysis.GetProducer(entry) is { IsNumericConstant: true } constant)
            EmitNumber(constant);
        else if (!TryPushWithoutVariable(entry.Type))
            _il.Emit(ILOpCode.Ldloc, GetLocal(entry));
    }

    /// <summary>
    /// Gets whether a value doesn't need a variable, because it is a constant or "this" and can be pushed again.
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    bool CanBeRepeated(in OperandStackEntry<TJvmType> entry) => IsThis(entry) || _analysis.GetProducer(entry) is { OpCode: OpCode.AconstNull } or { IsNumericConstant: true };

    /// <summary>
    /// Pops the values of the whole stack into the CIL variables that a merge point has for them.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="stack"></param>
    void StoreStackFor(in MergePoint mergePoint, OperandStack<TJvmType> stack)
    {
        if (!_layout.RequiresEmptyStack(mergePoint.Number))
            return;

        var index = mergePoint.StackCount;
        var isDropped = IsStackValueDropped(mergePoint.InstructionIndex);
        var values = _analysis.GetStackValues(mergePoint);
        foreach (var entry in stack)
        {
            index--;

            // after the merge point a value whose type is top can't be used
            PopInto(entry.Type, isDropped || values[index].Type.IsTop ? CilVariable.None : values[index].Variable);
        }
    }

    /// <summary>
    /// Pushes the values that <see cref="StoreStackFor"/> has popped.
    /// </summary>
    /// <param name="mergePoint"></param>
    void LoadStackAt(in MergePoint mergePoint)
    {
        if (!_layout.RequiresEmptyStack(mergePoint.Number) || IsStackValueDropped(mergePoint.InstructionIndex))
            return;

        var values = _analysis.GetStackValues(mergePoint);
        for (var i = _omittedExceptionCount; i < values.Length; i++)
            PushFrom(values[i].Type, values[i].Variable);
    }

    /// <summary>
    /// Gets whether an instruction only drops a value that would have to be stored in a CIL variable before. Java code often begins the handler
    /// of an exception like that. Then the value isn't stored, and the instruction isn't written.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsStackValueDropped(int index)
    {
        var opCode = _code[index].OpCode;
        if (opCode is not (OpCode.Pop or OpCode.Astore))
            return false;

        ref readonly var mergePoint = ref _analysis.GetMergePoint(index);
        if (mergePoint.StackCount != 1 || !_layout.RequiresEmptyStack(mergePoint.Number))
            return false;

        // null can replace an object in the variable
        return opCode == OpCode.Pop || _analysis.GetStackValues(mergePoint)[0].Type.Kind != JvmTypeKind.Null && _analysis.GetLoadCount(_analysis[index].Variable) == 0;
    }

    /// <summary>
    /// Writes an instruction that only rearranges the values on the stack, such as dup_x1.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="stack">The operand stack before.</param>
    void RearrangeStack(OpCode opCode, OperandStack<TJvmType> stack)
    {
        Span<int> sizes = stackalloc int[StackManagementForm.MaxValueCount];
        var entries = GetEntries(stack, sizes.Length);
        for (var i = 0; i < entries.Length; i++)
            sizes[i] = entries[i].Type.Size;

        // the analyzer has made sure that there is one
        var form = StackManagementForm.Find(opCode, sizes)!;
        var popCount = form.Popped.Length;
        if (form.Pushed.Length == 0)
        {
            for (var i = 0; i < popCount; i++)
                if (entries[i].Type.IsOnEvaluationStack)
                    _il.Emit(ILOpCode.Pop);
        }
        else if (popCount == 1)
        {
            if (stack.Top.Type.IsOnEvaluationStack)
                _il.Emit(ILOpCode.Dup);
        }
        else
        {
            var popped = Spill(stack, popCount);
            foreach (var stackIndex in form.Pushed)
                Reload(popped[stackIndex]);
        }
    }

    #endregion

}
