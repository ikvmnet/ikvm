using System;

namespace IKVM.CoreLib.CodeAnalysis;

/// <remarks>
/// The merge points: the types that arrive there on each path are merged. If that changes the ones that are known there, the code after the merge point
/// has to be verified again.
/// </remarks>
partial class MethodAnalyzer<TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod>
{

    /// <summary>
    /// The highest number of CIL variables, so that a class file can't use up all memory. One variable takes about 100 bytes, and a merge point needs one
    /// for each local variable if only branches from further down lead there. No Java compiler writes a method that needs nearly as many.
    /// </summary>
    const int MaxVariableCount = 1 << 23;

    /// <summary>
    /// How many local variables all merges for one method may look at together. With many exception handlers around instructions that change a local
    /// variable, a class file could be made so that the analysis takes hours. No Java compiler writes a method that needs nearly as many.
    /// </summary>
    const long MaxMergedLocalCount = 1L << 30;

    /// <summary>
    /// How many local variables the merges for the method have looked at so far.
    /// </summary>
    long _mergedLocalCount;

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
                AddMergePoint(i, isDeclared: false);
    }

    /// <summary>
    /// Adds a merge point. They have to be added in the order of the code.
    /// </summary>
    /// <param name="index">The index of the instruction.</param>
    /// <param name="isDeclared">Whether the class file declares the types there.</param>
    /// <returns>The merge point. The reference is valid until the next one is added.</returns>
    ref MergePoint AddMergePoint(int index, bool isDeclared)
    {
        ref var mergePoint = ref _mergePoints.Add(index, isDeclared);
        _states[index].MergePointNumber = mergePoint.Number;
        return ref mergePoint;
    }

    /// <summary>
    /// Prepares for a walk over all instructions, which finds everything anew but the types at the merge points.
    /// </summary>
    void BeginWalk()
    {
        _needsAnotherWalk = false;
        _firstChanged = int.MaxValue;
        _mergePoints.ClearVisited();
        ClearWalkNotes();
        _variables.Clear();
        _assertionStatusAccesses.Clear();
    }

    /// <summary>
    /// Finds the first merge point whose types have changed since the code after it was verified.
    /// </summary>
    /// <returns>Its number, or <see cref="MergePoint.None"/> if there is none.</returns>
    int FindChangedMergePoint()
    {
        for (; _firstChanged < _mergePoints.End; _firstChanged++)
            if (_mergePoints[_firstChanged].IsChanged)
                return _firstChanged;

        return MergePoint.None;
    }

    /// <summary>
    /// Notes that the types of a merge point have changed, so that the code after it has to be verified again.
    /// </summary>
    /// <param name="mergePoint"></param>
    void SetChanged(ref MergePoint mergePoint)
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
    void PassMergePoint(ref MergePoint mergePoint)
    {
        if (_hasTypes)
            MergeInto(ref mergePoint);

        mergePoint.IsVisited = true;

        // without types nothing has arrived here so far
        if (mergePoint.HasTypes)
            EnterMergePoint(ref mergePoint);
    }

    /// <summary>
    /// Goes to a merge point and takes over what is known there.
    /// </summary>
    /// <param name="mergePoint"></param>
    void EnterMergePoint(ref MergePoint mergePoint)
    {
        mergePoint.IsChanged = false;
        _hasTypes = true;
        _isReachable = _assignsVariables = !mergePoint.IsUnreachable;
        _isThisUninitialized = mergePoint.IsThisUninitialized;
        _haveLocalsChanged = true;

        if (_variables.Count + mergePoint.LocalCount + mergePoint.StackCount > MaxVariableCount)
            throw CreateTooManyLocalsException();

        // if only branches from further down lead here, nothing has arrived yet that could have brought a variable
        var locals = _mergePoints.GetLocals(mergePoint);
        for (var i = 0; i < locals.Length; i++)
            if (locals[i].Variable.IsNone && locals[i].Type.IsStoredInVariable)
                locals[i].Variable = _variables.Add(new(VariableOriginKind.LocalVariable, i));

        locals.CopyTo(_locals);
        Array.Clear(_locals, locals.Length, _maxLocals - locals.Length);

        _stackTop = 0;
        var values = _mergePoints.GetStackValues(mergePoint);
        for (var i = 0; i < values.Length; i++)
        {
            if (values[i].Variable.IsNone)
                values[i].Variable = _variables.Add(new(VariableOriginKind.OperandStack, i));

            Push(values[i].Type, OperandStackEntry<TJvmType>.UnknownProducer);
        }
    }

    #endregion

    #region Arriving at a merge point

    /// <summary>
    /// Merges the type state into an instruction that this one branches to.
    /// </summary>
    /// <param name="target">The index of the instruction.</param>
    void MergeInto(int target) => MergeInto(ref GetMergePoint(target));

    /// <summary>
    /// Merges the type state into a merge point.
    /// </summary>
    /// <param name="mergePoint"></param>
    void MergeInto(ref MergePoint mergePoint)
    {
        int stackCount = _stackEntries[_stackTop].Count;
        if (!mergePoint.HasTypes)
            Initialize(ref mergePoint, stackCount);

        if (mergePoint.StackCount != stackCount)
            throw CreateMismatchException(mergePoint, $"{stackCount} values on the operand stack instead of {mergePoint.StackCount}");

        MergeLocals(ref mergePoint);

        // the topmost value is the last one at the merge point
        var number = _stackTop;
        for (var i = stackCount - 1; i >= 0; i--)
        {
            MergeStackValue(ref mergePoint, i, _stackEntries[number].Type);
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

            ref var mergePoint = ref GetMergePoint(exceptionTable[i].Handler);
            if (!mergePoint.HasTypes)
                Initialize(ref mergePoint, stackCount: 1);

            if (mergePoint.StackCount != 1)
                throw CreateMismatchException(mergePoint, $"{mergePoint.StackCount} values on the operand stack of an exception handler");

            MergeLocals(ref mergePoint);
            MergeStackValue(ref mergePoint, 0, _caughtTypes[i]);
        }
    }

    /// <summary>
    /// Gets the merge point at an instruction. Without one the class file has no stack map frame there.
    /// </summary>
    /// <param name="target"></param>
    /// <returns></returns>
    ref MergePoint GetMergePoint(int target)
    {
        var number = _states[target].MergePointNumber;
        if (number == MergePoint.None)
            throw CreateException($"Expecting a stackmap frame at branch target {_code[target].Offset}");

        return ref _mergePoints[number];
    }

    /// <summary>
    /// Reserves memory for the values at a merge point where nothing has arrived before and that has no stack map frame. What arrives first
    /// determines its types.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="stackCount"></param>
    void Initialize(ref MergePoint mergePoint, int stackCount)
    {
        // what comes after the last local variable with a value can't be used there
        var localCount = _maxLocals;
        while (localCount > 0 && _locals[localCount - 1].Type.IsTop)
            localCount--;

        if (!_mergePoints.TryAddValues(ref mergePoint, localCount, stackCount))
            throw CreateTooManyLocalsException();

        // hardly any local variable stays a boolean, and a type that changes later can cost another walk
        var locals = _mergePoints.GetLocals(mergePoint);
        for (var i = 0; i < locals.Length; i++)
            locals[i].Type = _types.ToComputationalType(_locals[i].Type);

        mergePoint.IsThisUninitialized = _isThisUninitialized;
        SetChanged(ref mergePoint);
    }

    /// <summary>
    /// Merges the local variables into those of a merge point: their types, and with them the CIL variables.
    /// </summary>
    /// <param name="mergePoint"></param>
    void MergeLocals(ref MergePoint mergePoint)
    {
        if (_isThisUninitialized && !mergePoint.IsThisUninitialized)
        {
            if (mergePoint.IsDeclared)
                throw CreateMismatchException(mergePoint, "no other constructor has been called yet");

            mergePoint.IsThisUninitialized = true;
            SetChanged(ref mergePoint);
        }

        // a merge without local variables takes time, too
        var locals = _mergePoints.GetLocals(mergePoint);
        _mergedLocalCount += locals.Length + 1;
        if (_mergedLocalCount > MaxMergedLocalCount)
            throw CreateTooManyLocalsException();

        for (var i = 0; i < locals.Length; i++)
        {
            ref var known = ref locals[i];
            MergeType(ref mergePoint, ref known.Type, _locals[i].Type);

            if (known.Type.IsTop)
                known.Variable = CilVariable.None;
            else if (_assignsVariables && known.Type.IsStoredInVariable)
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
    void MergeStackValue(ref MergePoint mergePoint, int index, in VerificationType<TJvmType> type)
    {
        ref var known = ref _mergePoints.GetStackValues(mergePoint)[index];

        // in the first walk without stack map frames nothing is known yet
        if (known.Type.IsTop && !mergePoint.IsDeclared)
            known.Type = type;

        // a long or a double takes two places on the operand stack (JVMS 4.10.1.4), and top only one, so the frame has another height
        if (known.Type.IsTop && type.IsCategory2)
            throw CreateMismatchException(mergePoint, $"top on the operand stack instead of {GetDisplayName(type)}");

        var before = known.Type;
        MergeType(ref mergePoint, ref known.Type, type);
        if (known.Type.IsTop && !before.IsTop)
            throw CreateMismatchException(mergePoint, $"both {GetDisplayName(type)} and {GetDisplayName(before)} on the operand stack");

        if (!_assignsVariables)
            return;

        if (known.Variable.IsNone)
            known.Variable = _variables.Add(new(VariableOriginKind.OperandStack, index));

        if (type.IsStoredInVariable)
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
    void MergeType(ref MergePoint mergePoint, ref VerificationType<TJvmType> known, in VerificationType<TJvmType> arriving)
    {
        // Top: the value isn't used after the merge point, so it doesn't matter what it is
        if (known.IsTop || _types.IsSame(known, arriving))
            return;

        var merged = GetMergedType(mergePoint, known, arriving);
        if (_types.IsSame(known, merged))
            return;

        known = merged;
        SetChanged(ref mergePoint);
    }

    /// <summary>
    /// Gets what is known about a value that can have one of two different types.
    /// </summary>
    /// <param name="mergePoint"></param>
    /// <param name="known"></param>
    /// <param name="arriving"></param>
    /// <returns></returns>
    VerificationType<TJvmType> GetMergedType(in MergePoint mergePoint, in VerificationType<TJvmType> known, in VerificationType<TJvmType> arriving)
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

            // that both have the common type can be as uncertain as with a declared one
            merged = GetCommonType(known, arriving);
            if (IsUnchecked(known, merged) || IsUnchecked(arriving, merged))
                assignability = Assignability.Unchecked;
        }

        var isUnchecked = known.IsUnchecked || arriving.IsUnchecked || assignability == Assignability.Unchecked;
        return isUnchecked && merged.IsObject ? merged.AsUnchecked() : merged;
    }

    /// <summary>
    /// Gets whether a value can be used as another type, but without being certain that it has this type.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    bool IsUnchecked(in VerificationType<TJvmType> source, in VerificationType<TJvmType> target) => _types.GetAssignability(source, target) == Assignability.Unchecked;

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
    BytecodeVerificationException CreateMismatchException(in MergePoint mergePoint, string message) =>
        CreateException($"Inconsistent stackmap frames at branch target {_code[mergePoint.InstructionIndex].Offset}: {message}");

    /// <summary>
    /// Creates the exception for a method whose analysis would take too much time or memory.
    /// </summary>
    /// <returns></returns>
    BytecodeVerificationException CreateTooManyLocalsException() => CreateException("Too many local variables at too many branch targets");

    #endregion

}
