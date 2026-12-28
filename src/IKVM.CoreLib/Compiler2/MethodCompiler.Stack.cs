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
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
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
            if (_variables.IsOnEvaluationStack(entry.Type))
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
        if (!_variables.IsOnEvaluationStack(type))
            return;

        if (variable != CilVariable.None && _variables.IsStoredInVariable(type))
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
        if (!TryPushWithoutVariable(type))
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
            return !_variables.IsOnEvaluationStack(type);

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
    void Spill(OperandStack<TJvmType> stack, int count)
    {
        foreach (var entry in GetEntries(stack, count))
            if (_variables.IsStoredInVariable(entry.Type) && !CanBeRepeated(entry))
                _il.Emit(ILOpCode.Stloc, GetLocal(entry));
            else if (_variables.IsOnEvaluationStack(entry.Type))
                _il.Emit(ILOpCode.Pop);
    }

    /// <summary>
    /// Pushes a value again that <see cref="Spill"/> has popped.
    /// </summary>
    /// <param name="entry"></param>
    void Reload(in OperandStackEntry<TJvmType> entry)
    {
        if (IsThis(entry))
            EmitLoad(CilVariable.FromParameter(0));
        else if (GetProducer(entry) is { IsNumericConstant: true } constant)
            EmitNumber(constant);
        else if (!TryPushWithoutVariable(entry.Type))
            _il.Emit(ILOpCode.Ldloc, GetLocal(entry));
    }

    /// <summary>
    /// Gets whether a value doesn't need a variable, because it is a constant or "this" and can be pushed again.
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    bool CanBeRepeated(in OperandStackEntry<TJvmType> entry) => IsThis(entry) || GetProducer(entry) is { OpCode: OpCode.AconstNull } or { IsNumericConstant: true };

    /// <summary>
    /// Pops the values of the whole stack into the CIL variables that a merge point has for them.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="stack"></param>
    void StoreStackFor(MergePoint mergePoint, OperandStack<TJvmType> stack)
    {
        if (!_layout.PassesStackInVariables(mergePoint))
            return;

        var index = mergePoint.StackCount;
        var isDropped = IsStackValueDropped(mergePoint.InstructionIndex);
        var values = _analysis.GetStack(mergePoint);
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
    void LoadStackAt(MergePoint mergePoint)
    {
        if (!_layout.PassesStackInVariables(mergePoint) || IsStackValueDropped(mergePoint.InstructionIndex))
            return;

        var values = _analysis.GetStack(mergePoint);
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
        if (_analysis[index].MergePoint is not { StackCount: 1 } mergePoint || !_layout.PassesStackInVariables(mergePoint))
            return false;

        return _code[index].OpCode switch
        {
            OpCode.Pop => true,

            // null can replace an object in the variable
            OpCode.Astore => _analysis.GetStack(mergePoint)[0].Type.Kind != JvmTypeKind.Null && _variables.GetLoadCount(_analysis[index].Variable) == 0,
            _ => false,
        };
    }

    /// <summary>
    /// Writes an instruction that only rearranges the values on the stack, such as dup_x1.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="stack">The operand stack before.</param>
    void RearrangeStack(OpCode opCode, OperandStack<TJvmType> stack)
    {
        var form = _types.FindForm(opCode, stack)!;
        var popCount = form.Popped.Length;
        if (form.Pushed.Length == 0)
        {
            for (var i = 0; i < popCount; i++)
                if (_variables.IsOnEvaluationStack(stack[i].Type))
                    _il.Emit(ILOpCode.Pop);
        }
        else if (popCount == 1)
        {
            if (_variables.IsOnEvaluationStack(stack.Top.Type))
                _il.Emit(ILOpCode.Dup);
        }
        else
        {
            Spill(stack, popCount);
            foreach (var stackIndex in form.Pushed)
                Reload(stack[stackIndex]);
        }
    }

    #endregion

}
