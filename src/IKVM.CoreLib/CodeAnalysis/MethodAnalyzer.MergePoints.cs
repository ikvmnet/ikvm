using System;

namespace IKVM.CoreLib.CodeAnalysis;

partial class MethodAnalyzer<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// The number of the first merge point that can have changed since the code after it was verified.
    /// </summary>
    int _firstChanged;

    /// <summary>
    /// Whether another walk is necessary, because the types of a merge point have changed after the code after it had been verified.
    /// </summary>
    bool _needsAnotherWalk;

    /// <summary>
    /// Adds a merge point for each instruction that a branch or an exception leads to, if the class file has no stack map frames.
    /// </summary>
    void AddMergePoints()
    {
        for (var i = 0; i <= _code.Count; i++)
            if (_code.GetIncomingBranchCount(i) > 0)
                _analysis.AddMergePoint(i, isDeclared: false);
    }

    /// <summary>
    /// Prepares for a walk over all instructions, which finds everything anew but the types at the merge points.
    /// </summary>
    void BeginWalk()
    {
        _needsAnotherWalk = false;
        _firstChanged = int.MaxValue;
        foreach (var mergePoint in _analysis.MergePoints)
            mergePoint.IsVisited = false;

        _analysis.BeginPass();
        _variables.Clear();
        _assertionStatusAccesses.Clear();
    }

    /// <summary>
    /// Gets the first merge point whose types have changed since the code after it was verified, or <c>null</c> if there is none.
    /// </summary>
    /// <returns></returns>
    MergePoint? FindChangedMergePoint()
    {
        var mergePoints = _analysis.MergePoints;
        for (; _firstChanged < mergePoints.Length; _firstChanged++)
            if (mergePoints[_firstChanged].IsChanged)
                return mergePoints[_firstChanged];

        return null;
    }

    /// <summary>
    /// Notes that the types of a merge point have changed, so that the code after it has to be verified again.
    /// </summary>
    /// <param name="mergePoint"></param>
    void SetChanged(MergePoint mergePoint)
    {
        mergePoint.IsChanged = true;
        _needsAnotherWalk |= mergePoint.IsVisited;
        _firstChanged = Math.Min(_firstChanged, mergePoint.Number);
    }

    #region Going on at a merge point

    /// <summary>
    /// Goes on at a merge point that comes next in the code.
    /// </summary>
    /// <param name="mergePoint"></param>
    void PassMergePoint(MergePoint mergePoint)
    {
        if (_hasTypes)
            MergeInto(mergePoint);

        mergePoint.IsVisited = true;

        // without types nothing has arrived here so far
        if (mergePoint.HasTypes)
            EnterMergePoint(mergePoint);
    }

    /// <summary>
    /// Goes to a merge point and takes over what is known there.
    /// </summary>
    /// <param name="mergePoint"></param>
    void EnterMergePoint(MergePoint mergePoint)
    {
        mergePoint.IsChanged = false;
        _hasTypes = true;
        _isReachable = _assignsVariables = !mergePoint.IsUnreachable;
        _isThisUninitialized = mergePoint.IsThisUninitialized;
        _haveLocalsChanged = true;

        // if only branches from further down lead here, nothing has arrived yet that could have brought a variable
        var locals = _analysis.GetLocals(mergePoint);
        for (var i = 0; i < locals.Length; i++)
            if (locals[i].Variable.IsNone && _variables.IsStoredInVariable(locals[i].Type))
                locals[i].Variable = _variables.Add(new(VariableOriginKind.LocalVariable, i));

        locals.CopyTo(_locals);
        Array.Clear(_locals, locals.Length, _maxLocals - locals.Length);

        _stack = 0;
        var stack = _analysis.GetStack(mergePoint);
        for (var i = 0; i < stack.Length; i++)
        {
            if (stack[i].Variable.IsNone)
                stack[i].Variable = _variables.Add(new(VariableOriginKind.OperandStack, i));

            Push(stack[i].Type, OperandStackEntry<TJvmType>.UnknownProducer);
        }
    }

    #endregion

    #region Arriving at a merge point

    /// <summary>
    /// Merges the type state into an instruction that this one branches to.
    /// </summary>
    /// <param name="target">The index of the instruction.</param>
    void MergeInto(int target) => MergeInto(GetMergePoint(target));

    /// <summary>
    /// Merges the type state into a merge point.
    /// </summary>
    /// <param name="mergePoint"></param>
    void MergeInto(MergePoint mergePoint)
    {
        int stackCount = _stackEntries[_stack].Count;
        if (!mergePoint.HasTypes)
            Initialize(mergePoint, stackCount);

        if (mergePoint.StackCount != stackCount)
            throw CreateMismatchException(mergePoint, $"{stackCount} values on the operand stack instead of {mergePoint.StackCount}");

        MergeLocals(mergePoint);

        // the topmost value is the last one at the merge point
        var number = _stack;
        for (var i = stackCount - 1; i >= 0; i--)
        {
            MergeStackValue(mergePoint, i, _stackEntries[number].Type);
            number = _stackEntries[number].Below;
        }
    }

    /// <summary>
    /// Merges the type state into the handlers of all exceptions that the instruction can throw. For them only the exception is on the operand
    /// stack.
    /// </summary>
    void MergeIntoExceptionHandlers()
    {
        _haveLocalsChanged = false;

        var exceptionTable = _code.ExceptionTable;
        for (var i = 0; i < exceptionTable.Length; i++)
        {
            if (!exceptionTable[i].Covers(_index))
                continue;

            var mergePoint = GetMergePoint(exceptionTable[i].Handler);
            if (!mergePoint.HasTypes)
                Initialize(mergePoint, stackCount: 1);

            if (mergePoint.StackCount != 1)
                throw CreateMismatchException(mergePoint, $"{mergePoint.StackCount} values on the operand stack of an exception handler");

            MergeLocals(mergePoint);
            MergeStackValue(mergePoint, 0, _analysis.CaughtTypes[i]);
        }
    }

    /// <summary>
    /// Gets the merge point at an instruction. Without one the class file has no stack map frame there.
    /// </summary>
    /// <param name="target"></param>
    /// <returns></returns>
    MergePoint GetMergePoint(int target) => _states[target].MergePoint ?? throw CreateException($"Expecting a stackmap frame at branch target {_code[target].Offset}");

    /// <summary>
    /// Reserves memory for the values at a merge point where nothing has arrived before and that has no stack map frame. What arrives first
    /// determines its types.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="stackCount"></param>
    void Initialize(MergePoint mergePoint, int stackCount)
    {
        // what comes after the last local variable with a value can't be used there
        var localCount = _maxLocals;
        while (localCount > 0 && _locals[localCount - 1].Type.IsTop)
            localCount--;

        if (!_analysis.TryAddValues(mergePoint, localCount, stackCount))
            throw CreateException("Too many local variables at too many branch targets");

        // hardly any local variable stays a boolean, and a type that changes later can cost another walk
        var locals = _analysis.GetLocals(mergePoint);
        for (var i = 0; i < locals.Length; i++)
            locals[i].Type = _types.ToComputationalType(_locals[i].Type);

        mergePoint.IsThisUninitialized = _isThisUninitialized;
        SetChanged(mergePoint);
    }

    /// <summary>
    /// Merges the local variables into those of a merge point: their types, and with them the CIL variables.
    /// </summary>
    /// <param name="mergePoint"></param>
    void MergeLocals(MergePoint mergePoint)
    {
        if (_isThisUninitialized && !mergePoint.IsThisUninitialized)
        {
            if (mergePoint.IsDeclared)
                throw CreateMismatchException(mergePoint, "no other constructor has been called yet");

            mergePoint.IsThisUninitialized = true;
            SetChanged(mergePoint);
        }

        var locals = _analysis.GetLocals(mergePoint);
        for (var i = 0; i < locals.Length; i++)
        {
            ref var known = ref locals[i];
            MergeType(mergePoint, ref known.Type, _locals[i].Type);

            if (known.Type.IsTop)
                known.Variable = CilVariable.None;
            else if (_assignsVariables && _variables.IsStoredInVariable(known.Type))
                known.Variable = _variables.Merge(known.Variable, _locals[i].Variable, known.Type);
        }
    }

    /// <summary>
    /// Merges a value on the operand stack into that of a merge point. The value may have to be stored in the CIL variable that the merge point
    /// has for it.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="index">The position of the value from the bottom of the stack.</param>
    /// <param name="type"></param>
    void MergeStackValue(MergePoint mergePoint, int index, in VerificationType<TJvmType> type)
    {
        ref var known = ref _analysis.GetStack(mergePoint)[index];

        // in the first walk without stack map frames nothing is known yet
        if (known.Type.IsTop && !mergePoint.IsDeclared)
            known.Type = type;

        // a long or a double takes two places on the operand stack (JVMS 4.10.1.4), and top only one, so the frame has another height
        if (known.Type.IsTop && type.IsCategory2)
            throw CreateMismatchException(mergePoint, $"top on the operand stack instead of {GetDisplayName(type)}");

        var before = known.Type;
        MergeType(mergePoint, ref known.Type, type);
        if (known.Type.IsTop && !before.IsTop)
            throw CreateMismatchException(mergePoint, $"both {GetDisplayName(type)} and {GetDisplayName(before)} on the operand stack");

        if (!_assignsVariables)
            return;

        if (known.Variable.IsNone)
            known.Variable = _variables.Add(new(VariableOriginKind.OperandStack, index));

        if (_variables.IsStoredInVariable(type))
            _variables.AddValue(known.Variable, type, known.Type);
    }

    #endregion

    #region Merging types

    /// <summary>
    /// Merges the type of a value that arrives at a merge point into what is known there.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="known">The type that the value has if it comes from elsewhere. Receives what is true for both.</param>
    /// <param name="arriving">The type that the value has if it comes from here.</param>
    void MergeType(MergePoint mergePoint, ref VerificationType<TJvmType> known, in VerificationType<TJvmType> arriving)
    {
        // Top: the value isn't used after the merge point, so it doesn't matter what it is
        if (known.IsTop || _types.IsSame(known, arriving))
            return;

        var merged = GetMergedType(mergePoint, known, arriving);
        if (_types.IsSame(known, merged))
            return;

        known = merged;
        SetChanged(mergePoint);
    }

    /// <summary>
    /// Gets what is known about a value that can have one of two different types.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="known"></param>
    /// <param name="arriving"></param>
    /// <returns></returns>
    VerificationType<TJvmType> GetMergedType(MergePoint mergePoint, in VerificationType<TJvmType> known, in VerificationType<TJvmType> arriving)
    {
        // one is a boolean and the other one isn't
        if (known.IsInt && arriving.IsInt)
            return _types.Int;

        var merged = known;
        var assignability = _types.GetAssignability(arriving, known);
        if (assignability == Assignability.NotAssignable)
        {
            if (mergePoint.IsDeclared)
                throw CreateMismatchException(mergePoint, $"{GetDisplayName(arriving)} is not assignable to {GetDisplayName(known)}");

            merged = GetCommonType(known, arriving);
        }

        var isUnchecked = known.IsUnchecked || arriving.IsUnchecked || assignability == Assignability.Unchecked;
        return isUnchecked && merged.IsObject ? merged.AsUnchecked() : merged;
    }

    /// <summary>
    /// Gets the type that two values have in common, neither of which can be used as the other one.
    /// </summary>
    /// <param name="known"></param>
    /// <param name="arriving"></param>
    /// <returns></returns>
    VerificationType<TJvmType> GetCommonType(in VerificationType<TJvmType> known, in VerificationType<TJvmType> arriving)
    {
        if (known.IsObject && arriving.IsObject)
            return _types.GetCommonSuperclass(arriving, known);

        return known.Kind == JvmTypeKind.Null && arriving.IsObject ? arriving : VerificationType<TJvmType>.Top;
    }

    /// <summary>
    /// Creates the exception for a type state that doesn't fit a merge point.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="message"></param>
    /// <returns></returns>
    BytecodeVerificationException CreateMismatchException(MergePoint mergePoint, string message) =>
        CreateException($"Inconsistent stackmap frames at branch target {_code[mergePoint.InstructionIndex].Offset}: {message}");

    #endregion

}
