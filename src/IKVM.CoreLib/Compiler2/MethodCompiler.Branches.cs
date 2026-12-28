using System;
using System.Collections.Generic;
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
/// stay on the evaluation stack there (see <see cref="EmptyStackFinder"/>). Then they are stored in CIL variables before, and loaded again
/// afterwards.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The label at an instruction.
    /// </summary>
    /// <param name="IsDefined">Whether there is one, because something branches there.</param>
    /// <param name="Label"></param>
    readonly record struct InstructionLabel(bool IsDefined, TLabel Label);

    /// <summary>
    /// How many instructions <see cref="IsEndlessLoop"/> looks at.
    /// </summary>
    const int MaxLoopLength = 100;

    readonly ArrayBuilder<InstructionLabel> _labels = new();

    /// <summary>
    /// The values of the stack that have been spilled before an instruction at the border of a try block, by the index of the instruction. A merge
    /// point has CIL variables of its own for them.
    /// </summary>
    readonly Dictionary<int, SpilledValues> _spilledAtBorder = [];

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
        _labels.AddDefault(_code.Count + 1);
        _markedInstruction = null;
        _spilledAtBorder.Clear();
    }

    #region Labels

    /// <summary>
    /// Gets the label at an instruction.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    TLabel GetLabel(int index)
    {
        ref var label = ref _labels[index];
        if (!label.IsDefined)
            label = new(true, _il.DefineLabel());

        return label.Label;
    }

    /// <summary>
    /// Forgets the labels of a fault handler, because every copy of it needs its own.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="end"></param>
    void ClearLabels(int start, int end) => _labels.AsSpan(start, end - start).Clear();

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
        if (_analysis[index].MergePoint != null || _labels[index].IsDefined)
            _il.MarkLabel(GetLabel(index));
    }

    #endregion

    #region Falling through

    /// <summary>
    /// Goes on at a merge point, or at the first instruction of a try block: writes the label, and loads the values that have been stored
    /// in CIL variables for it.
    /// </summary>
    /// <param name="index"></param>
    void EnterInstruction(int index)
    {
        MarkInstruction(index);
        _markedInstruction = null;

        if (_analysis[index].MergePoint is { } mergePoint)
        {
            LoadStackAt(mergePoint);
        }
        else if (_spilledAtBorder.TryGetValue(index, out var spilled))
        {
            var stack = _analysis.GetIncomingStack(index);
            var entries = GetEntries(stack, stack.Count);
            for (var i = entries.Length - 1 - _omittedExceptionCount; i >= 0; i--)
                Reload(entries[i], spilled[i]);
        }
    }

    /// <summary>
    /// Falls through to the next instruction, which is a merge point or belongs to another try block.
    /// </summary>
    /// <param name="index">The index of the next instruction.</param>
    void FallThroughTo(int index)
    {
        var stack = _analysis.GetOutgoingStack(index - 1);
        if (_analysis[index].MergePoint is { } mergePoint)
            StoreStackFor(mergePoint, stack);
        else if (CountOnEvaluationStack(stack) > 0)
            _spilledAtBorder[index] = Spill(stack, stack.Count);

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

        return !_layout.PassesStackInVariables(_analysis[target].MergePoint!) || CountOnEvaluationStack(_analysis.GetOutgoingStack(source)) == 0;
    }

    /// <summary>
    /// Writes a conditional branch.
    /// </summary>
    /// <param name="condition"></param>
    /// <param name="source">The instruction that branches.</param>
    /// <param name="target"></param>
    void BranchIf(BranchCondition condition, int source, int target)
    {
        // Both ways lead to the target, so only the operands are popped. The JIT of .NET 9 to 11 fails if a branch over nothing stands before two try
        // blocks that begin at the same place.
        if (IsNext(source, target))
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
        Branch(source, target);
        _il.MarkLabel(next);
    }

    /// <summary>
    /// Writes an unconditional branch.
    /// </summary>
    /// <param name="source">The instruction that branches.</param>
    /// <param name="target"></param>
    /// <param name="canFallThrough">Whether the code may fall through to the target if that comes next. It can't if more is written for the instruction.</param>
    void Branch(int source, int target, bool canFallThrough = true)
    {
        if (target <= source)
            KeepThisAlive(source);

        StoreStackFor(_analysis[target].MergePoint!, _analysis.GetOutgoingStack(source));
        if (_layout.Blocks.LeavesTryBlock(source, target))
            _il.Emit(ILOpCode.Leave, GetLabel(target));
        else if (!canFallThrough || !IsNext(source, target))
            _il.Emit(ILOpCode.Br, GetLabel(target));
    }

    /// <summary>
    /// Gets whether nothing is written between a branch and its target.
    /// </summary>
    /// <param name="source">An instruction of the range that is being written.</param>
    /// <param name="target"></param>
    /// <returns></returns>
    bool IsNext(int source, int target)
    {
        for (var i = source + 1; i < _rangeEnd; i++)
        {
            if (i == target)
                return true;

            // a merge point loads the values of the stack that have been stored in CIL variables for it, even if its instruction is a nop
            if (_analysis[i].IsReachable && (_code[i].OpCode != OpCode.Nop || _analysis[i].MergePoint is { StackCount: > 0 }))
                return false;
        }

        // the target can be the first instruction of the next range, with nothing but the beginning of try blocks in between
        var item = _layoutIndex + 1;
        while (item < _layout.Items.Count && _layout.Items[item].Kind == LayoutItemKind.TryBegin)
            item++;

        return item < _layout.Items.Count && _layout.Items[item] is { Kind: LayoutItemKind.Instructions } nextRange && nextRange.Start == target;
    }

    /// <summary>
    /// Gets whether a goto leads back to itself through others. One that leads to itself directly is an ordinary branch.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsEndlessLoop(int index)
    {
        var next = _code[index].BranchTarget;
        if (next == index)
            return false;

        for (var i = 0; i < MaxLoopLength && next != index && _code[next].OpCode is OpCode.Goto or OpCode.Nop; i++)
            next = _code[next].OpCode == OpCode.Goto ? _code[next].BranchTarget : next + 1;

        return next == index;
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
    /// Writes what only pops the operands of a condition.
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
        if (!_classSystem.IsConstructor(_method) || _analysis[index].IsThisUninitialized)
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
        if (_system.GetMethod(_currentClass, StringConstants.FINALIZE, StringConstants.SIG_VOID, true) is not { } finalizer)
            return false;

        var declaringType = _system.GetDeclaringType(finalizer);
        return !_system.IsSameType(declaringType, _system.TypeOfJavaLangObject)
            && !_system.IsSameType(declaringType, _system.TypeOfCliSystemObject)
            && !_system.IsSameType(declaringType, _system.TypeOfJavaLangThrowable)
            && !_system.IsSameType(declaringType, _system.TypeOfCliSystemException);
    }

    #endregion

}
