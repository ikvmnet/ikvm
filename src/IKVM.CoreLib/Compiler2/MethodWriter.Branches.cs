using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Collections;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Branches, and everything else that happens where control flow paths meet or a try block ends. The values on the operand stack often can't
/// stay on the evaluation stack there (see <see cref="EvaluationStack"/>). Then they are stored in CIL variables before, and loaded again
/// afterwards.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The labels that instructions have got so far.
    /// </summary>
    readonly ArrayBuilder<TLabel> _labels = new();

    /// <summary>
    /// For each instruction the position of its label in <see cref="_labels"/>, beginning with 1, or 0 if it has none yet.
    /// </summary>
    readonly ArrayBuilder<int> _labelNumbers = new();

    /// <summary>
    /// The index of the instruction whose label has already been written, because a try block begins with it.
    /// </summary>
    int? _markedInstruction;

    /// <summary>
    /// Whether objects of the class have a finalizer, so that "this" has to be kept alive in its constructors. It is <c>null</c> as long as
    /// no constructor has asked.
    /// </summary>
    bool? _keepsThisAlive;

    /// <summary>
    /// Forgets the labels of the last method.
    /// </summary>
    void ResetLabels()
    {
        _labels.Clear();
        _labelNumbers.Clear();
        _labelNumbers.AddDefault(_code.Count + 1);
        _markedInstruction = null;
    }

    #region Labels

    /// <summary>
    /// Gets the label at an instruction.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    TLabel GetLabel(int index)
    {
        ref var number = ref _labelNumbers[index];
        if (number == 0)
        {
            _labels.Add(_il.DefineLabel());
            number = _labels.Count;
        }

        return _labels[number - 1];
    }

    /// <summary>
    /// Forgets the labels of a fault handler, because every copy of it needs its own.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="end"></param>
    void ClearLabels(int start, int end) => _labelNumbers.AsSpan(start, end - start).Clear();

    /// <summary>
    /// Writes the label at an instruction. If a try block begins with the instruction, the label has to be before the block. Branches from inside
    /// of the block can lead there, too.
    /// </summary>
    /// <param name="index"></param>
    void MarkInstruction(int index)
    {
        if (_markedInstruction == index)
            return;

        _markedInstruction = index;
        if (_analysis[index].MergePointNumber != MergePoint.None || _labelNumbers[index] != 0)
            _il.MarkLabel(GetLabel(index));
    }

    #endregion

    #region Falling through

    /// <summary>
    /// Goes on at a merge point, or after the border of a try block: writes the label, the scopes and the line, and loads the values of the stack that
    /// have been stored in variables.
    /// </summary>
    /// <param name="index"></param>
    void EnterInstruction(int index)
    {
        MarkInstruction(index);
        _markedInstruction = null;

        // The line comes after the label. In code for debugging it is an instruction of its own, at which a debugger can stop, and a branch must not skip
        // that. But it comes before the values, which would have the line of the handler before them otherwise.
        EmitSymbols(_code[index].Offset);

        if (_analysis[index].MergePointNumber != MergePoint.None)
        {
            LoadStackAt(_analysis.GetMergePoint(index));
            return;
        }

        // the instruction before is in another try block, so FallThroughTo has spilled everything
        var stack = _analysis.GetIncomingStack(index);
        var entries = GetEntries(stack, stack.Count);
        for (var i = entries.Length - 1 - _omittedExceptionCount; i >= 0; i--)
            Reload(entries[i]);
    }

    /// <summary>
    /// Falls through to the next instruction, which is a merge point or belongs to another try block.
    /// </summary>
    /// <param name="index">The index of the next instruction.</param>
    void FallThroughTo(int index)
    {
        var stack = _analysis.GetOutgoingStack(index - 1);
        if (_analysis[index].MergePointNumber != MergePoint.None)
            StoreStackFor(_analysis.GetMergePoint(index), stack);
        else if (CountOnEvaluationStack(stack) > 0)
            Spill(stack, stack.Count);

        if (_layout.Blocks.LeavesTryBlock(index - 1, index))
            _il.Emit(ILOpCode.Leave, GetLabel(index));
    }

    #endregion

    #region Branches

    /// <summary>
    /// Gets whether a single CIL instruction can branch from one instruction to another one: neither a try block ends nor has a value to be
    /// stored in a CIL variable.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    bool IsDirect(int source, int target)
    {
        if (_layout.Blocks.LeavesTryBlock(source, target))
            return false;

        return !_layout.RequiresEmptyStack(_analysis[target].MergePointNumber) || CountOnEvaluationStack(_analysis.GetOutgoingStack(source)) == 0;
    }

    /// <summary>
    /// Writes a conditional branch.
    /// </summary>
    /// <param name="condition"></param>
    /// <param name="source">The instruction that branches.</param>
    /// <param name="target"></param>
    void BranchIf(BranchCondition condition, int source, int target)
    {
        // both ways lead to the target, so only the operands are popped
        if (IsNext(source, target, _layoutIndex))
        {
            EmitPopOperands(condition);
            return;
        }

        if (IsDirect(source, target))
        {
            if (target <= source)
                KeepThisAlive(source);

            EmitBranch(condition, GetLabel(target));
            return;
        }

        // the opposite condition skips what has to be done before the branch
        var next = _il.DefineLabel();
        EmitBranch(condition.Negated, next);
        BranchTo(source, target);
        _il.MarkLabel(next);
    }

    /// <summary>
    /// Writes an unconditional branch.
    /// </summary>
    /// <param name="source">The instruction that branches.</param>
    /// <param name="target"></param>
    /// <param name="canFallThrough">Whether the code may fall through to the target if that comes next. It can't if more is written for the instruction.</param>
    void BranchTo(int source, int target, bool canFallThrough = true)
    {
        if (target <= source)
            KeepThisAlive(source);

        StoreStackFor(_analysis.GetMergePoint(target), _analysis.GetOutgoingStack(source));
        if (_layout.Blocks.LeavesTryBlock(source, target))
            _il.Emit(ILOpCode.Leave, GetLabel(target));
        else if (!canFallThrough || !IsNext(source, target, _layoutIndex))
            _il.Emit(ILOpCode.Br, GetLabel(target));
    }

    /// <summary>
    /// Gets whether nothing is written between a branch and its target.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <param name="item">The index of the layout item that the branch belongs to.</param>
    /// <returns></returns>
    bool IsNext(int source, int target, int item)
    {
        for (var i = source + 1; i < _layout.Items[item].End; i++)
        {
            if (i == target)
                return true;

            // a merge point loads the values of the stack that have been stored in CIL variables for it, even if its instruction is a nop
            if (_analysis[i].IsReachable && (_code[i].OpCode != OpCode.Nop || _analysis.GetMergePoint(i).StackCount > 0))
                return false;
        }

        // the target can be the first instruction of the next range, with nothing but the beginning of try blocks in between, or the end of a fault handler
        item++;
        while (item < _layout.Items.Length && _layout.Items[item].Kind == LayoutItemKind.TryBegin)
            item++;

        return item < _layout.Items.Length && _layout.Items[item] is { Kind: LayoutItemKind.Instructions or LayoutItemKind.FaultExit } next && next.Start == target;
    }

    /// <summary>
    /// Writes a branch that leads to itself. If a switch leads to two empty blocks that branch to each other, the JIT never comes to an end
    /// (.NET Framework, and .NET 8 to 11). With this one it does.
    /// </summary>
    /// <param name="source"></param>
    void LoopForever(int source)
    {
        var label = _il.DefineLabel();
        _il.MarkLabel(label);
        KeepThisAlive(source);
        _il.Emit(ILOpCode.Br, label);
    }

    #endregion

    #region Conditions

    /// <summary>
    /// Writes the instructions that drop the operands of a condition.
    /// </summary>
    /// <param name="condition"></param>
    void EmitPopOperands(BranchCondition condition)
    {
        _il.Emit(ILOpCode.Pop);
        if (condition.SecondOperand == ComparisonOperand.Value)
            _il.Emit(ILOpCode.Pop);
    }

    /// <summary>
    /// Writes a branch that is taken if a condition is true.
    /// </summary>
    /// <param name="condition"></param>
    /// <param name="target"></param>
    void EmitBranch(BranchCondition condition, TLabel target)
    {
        // brfalse and brtrue compare with zero or null themselves
        if (condition is { SecondOperand: not ComparisonOperand.Value, TrueFor: ComparisonResults.Equal or ComparisonResults.LessOrGreater })
        {
            _il.Emit(condition.TrueFor == ComparisonResults.Equal ? ILOpCode.Brfalse : ILOpCode.Brtrue, target);
            return;
        }

        if (condition.SecondOperand == ComparisonOperand.Zero)
            _il.EmitLdc_I4(0);

        // There is no bne without .un, and the JIT of .NET 8 and 9 remembers that this comparison was unsigned. If x > 0 follows after x != 0, it can make
        // one comparison of the two, which is unsigned as well. Then every negative number is greater than 0. After ceq that doesn't happen. For a NaN ceq
        // pushes 0, and two values are unequal if one of them is a NaN.
        if ((condition.TrueFor & ~ComparisonResults.Unordered) == ComparisonResults.LessOrGreater)
        {
            _il.Emit(ILOpCode.Ceq);
            _il.Emit(ILOpCode.Brfalse, target);
            return;
        }

        _il.Emit(condition.BranchOpCode, target);
    }

    /// <summary>
    /// Writes instructions that push 1 if a condition is true, otherwise 0.
    /// </summary>
    /// <param name="condition"></param>
    void EmitValue(BranchCondition condition)
    {
        if (condition.SecondOperand == ComparisonOperand.Zero)
            _il.EmitLdc_I4(0);
        else if (condition.SecondOperand == ComparisonOperand.Null)
            _il.Emit(ILOpCode.Ldnull);

        if (condition.ComparisonOpCode is { } comparison)
        {
            _il.Emit(comparison);
            return;
        }

        // for all others there is an instruction for the opposite
        _il.Emit(condition.Negated.ComparisonOpCode!.Value);
        _il.EmitLdc_I4(0);
        _il.Emit(ILOpCode.Ceq);
    }

    #endregion

    #region Finalizers

    /// <summary>
    /// Keeps the garbage collector from finalizing the object that a constructor is executed on.
    /// </summary>
    /// <remarks>
    /// .NET may finalize an object while its own methods are still executed. In Java a finalizer has to wait for the end of the constructor
    /// (JLS 12.6). So the object has to be used at every exit of the constructor, and in every loop, because that may never end.
    /// </remarks>
    /// <param name="index"></param>
    void KeepThisAlive(int index)
    {
        if (!_context.IsConstructor(_method) || _analysis[index].IsThisUninitialized)
            return;

        if (!(_keepsThisAlive ??= HasFinalizer()))
            return;

        _il.EmitLdarg(0);
        EmitCall(HelperMethod.KeepAlive);
    }

    /// <summary>
    /// Gets whether the objects of the class have a finalizer that does something. Those of the base classes do nothing.
    /// </summary>
    /// <returns></returns>
    bool HasFinalizer()
    {
        var declaringType = _context.FindDeclaringType(_currentClass, StringConstants.FINALIZE, StringConstants.SIG_VOID);
        return !_context.IsNil(declaringType)
            && !_context.IsSameType(declaringType, _context.TypeOfJavaLangObject)
            && !_context.IsSameType(declaringType, _context.TypeOfCliSystemObject)
            && !_context.IsSameType(declaringType, _context.TypeOfJavaLangThrowable)
            && !_context.IsSameType(declaringType, _context.TypeOfCliSystemException);
    }

    #endregion

}
