using System;

namespace IKVM.CoreLib.CodeAnalysis;

partial class BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// Merges what is known at one instruction into the merge points that it leads to.
    /// </summary>
    /// <remarks>
    /// If the class file declares the types of a merge point, everything that arrives there must be assignable to them (JVMS 4.10.1.4).
    /// Otherwise they are the most specific types that everything which arrives has in common (JVMS 4.10.2.2). In both cases a type can become
    /// less certain by what arrives: an object can turn out to be unchecked, and a boolean to be any int.
    /// </remarks>
    sealed class TypeStateMerger
    {

        readonly VerificationTypeSystem<TJvmVerifierSystem, TJvmType> _types;
        readonly MethodAnalysis<TJvmType> _analysis;
        readonly TypeState _state;

        /// <summary>
        /// The number of the first merge point that can have changed since the code after it was verified.
        /// </summary>
        int _firstChanged;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="verifier"></param>
        public TypeStateMerger(BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> verifier)
        {
            _types = verifier.Types;
            _analysis = verifier._analysis;
            _state = verifier._state;
        }

        /// <summary>
        /// Gets whether another pass is necessary, because the types of a merge point have changed after the code after it had been verified.
        /// </summary>
        public bool NeedsAnotherPass { get; private set; }

        /// <summary>
        /// Prepares for a pass over all instructions of the method.
        /// </summary>
        public void BeginPass()
        {
            NeedsAnotherPass = false;
            _firstChanged = int.MaxValue;
            foreach (var mergePoint in _analysis.MergePoints)
                mergePoint.IsVisited = false;
        }

        /// <summary>
        /// Gets the first merge point whose types have changed since the code after it was verified, or <c>null</c> if there is none.
        /// </summary>
        /// <returns></returns>
        public MergePoint? FindChanged()
        {
            var mergePoints = _analysis.MergePoints;
            for (; _firstChanged < mergePoints.Length; _firstChanged++)
                if (mergePoints[_firstChanged].IsChanged)
                    return mergePoints[_firstChanged];

            return null;
        }

        /// <summary>
        /// Records that the types of a merge point have changed, so that the code after it has to be verified again.
        /// </summary>
        /// <param name="mergePoint"></param>
        void SetChanged(MergePoint mergePoint)
        {
            mergePoint.IsChanged = true;
            NeedsAnotherPass |= mergePoint.IsVisited;
            _firstChanged = Math.Min(_firstChanged, mergePoint.Number);
        }

        /// <summary>
        /// Goes on at a merge point with what is known there.
        /// </summary>
        /// <param name="mergePoint"></param>
        public void Enter(MergePoint mergePoint)
        {
            mergePoint.IsChanged = false;
            _state.SetToMergePoint(mergePoint);
        }

        /// <summary>
        /// Merges the type state into an instruction that the current one branches to.
        /// </summary>
        /// <param name="target"></param>
        public void MergeInto(int target) => MergeInto(GetMergePoint(target));

        /// <summary>
        /// Merges the type state into a merge point.
        /// </summary>
        /// <param name="mergePoint"></param>
        public void MergeInto(MergePoint mergePoint)
        {
            if (!mergePoint.HasTypes)
            {
                Initialize(mergePoint, _state.Stack.Count);
                CopyStackTo(mergePoint);
            }

            if (mergePoint.StackCount != _state.Stack.Count)
                throw CreateMismatchException(mergePoint, $"{_state.Stack.Count} values on the operand stack instead of {mergePoint.StackCount}");

            MergeLocals(mergePoint);

            var index = mergePoint.StackCount;
            foreach (var entry in _state.Stack)
                MergeStackValue(mergePoint, --index, entry.Type);
        }

        /// <summary>
        /// Merges the type state into the handlers of all exceptions that the instruction can throw. For them only the exception is on the
        /// operand stack.
        /// </summary>
        public void MergeIntoExceptionHandlers()
        {
            _state.HaveLocalsChanged = false;

            var exceptionTable = _analysis.Code.ExceptionTable;
            for (var i = 0; i < exceptionTable.Length; i++)
            {
                if (!exceptionTable[i].Covers(_state.InstructionIndex))
                    continue;

                var mergePoint = GetMergePoint(exceptionTable[i].Handler);
                if (!mergePoint.HasTypes)
                {
                    Initialize(mergePoint, stackCount: 1);
                    _analysis.GetStack(mergePoint)[0] = _analysis.CaughtTypes[i];
                }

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
        MergePoint GetMergePoint(int target) => _analysis[target].MergePoint ?? throw _state.CreateException($"Expecting a stackmap frame at branch target {_analysis.Code[target].Offset}");

        /// <summary>
        /// Reserves memory for the types of a merge point at which nothing has arrived before, and sets those of the local variables.
        /// </summary>
        /// <param name="mergePoint"></param>
        /// <param name="stackCount"></param>
        void Initialize(MergePoint mergePoint, int stackCount)
        {
            var arriving = _state.UsedLocals;
            if (!_analysis.TryAddTypes(mergePoint, arriving.Length, stackCount))
                throw _state.CreateException("Too many local variables at too many branch targets");

            var locals = _analysis.GetLocals(mergePoint);

            // hardly any local variable stays a boolean, and a type that changes later can cost another pass
            for (var i = 0; i < locals.Length; i++)
                locals[i] = _types.ToComputationalType(arriving[i]);

            mergePoint.IsThisUninitialized = _state.IsThisUninitialized;
            SetChanged(mergePoint);
        }

        /// <summary>
        /// Copies the types of the values on the operand stack.
        /// </summary>
        /// <param name="mergePoint"></param>
        void CopyStackTo(MergePoint mergePoint)
        {
            var types = _analysis.GetStack(mergePoint);
            var index = types.Length;
            foreach (var entry in _state.Stack)
                types[--index] = entry.Type;
        }

        /// <summary>
        /// Merges the types of the local variables.
        /// </summary>
        /// <param name="mergePoint"></param>
        void MergeLocals(MergePoint mergePoint)
        {
            if (_state.IsThisUninitialized && !mergePoint.IsThisUninitialized)
            {
                if (mergePoint.IsDeclared)
                    throw CreateMismatchException(mergePoint, "no other constructor has been called yet");

                mergePoint.IsThisUninitialized = true;
                SetChanged(mergePoint);
            }

            var arriving = _state.Locals;
            var locals = _analysis.GetLocals(mergePoint);
            for (var i = 0; i < locals.Length; i++)
                SetType(mergePoint, ref locals[i], MergeTypes(mergePoint, locals[i], arriving[i]));
        }

        /// <summary>
        /// Merges the type of a value on the operand stack.
        /// </summary>
        /// <param name="mergePoint"></param>
        /// <param name="index">The position of the value from the bottom of the stack.</param>
        /// <param name="type"></param>
        void MergeStackValue(MergePoint mergePoint, int index, VerificationType<TJvmType> type)
        {
            ref var target = ref _analysis.GetStack(mergePoint)[index];

            // a long or a double takes two places on the operand stack (JVMS 4.10.1.4), and top only one, so the frame has another height
            if (_types.IsTop(target) && _types.IsCategory2(type))
                throw CreateMismatchException(mergePoint, $"top on the operand stack instead of {_state.GetDisplayName(type)}");

            var merged = MergeTypes(mergePoint, target, type);
            if (_types.IsTop(merged) && !_types.IsTop(target))
                throw CreateMismatchException(mergePoint, $"both {_state.GetDisplayName(type)} and {_state.GetDisplayName(target)} on the operand stack");

            SetType(mergePoint, ref target, merged);
        }

        /// <summary>
        /// Sets a type of a merge point.
        /// </summary>
        /// <param name="mergePoint"></param>
        /// <param name="target"></param>
        /// <param name="type"></param>
        void SetType(MergePoint mergePoint, ref VerificationType<TJvmType> target, VerificationType<TJvmType> type)
        {
            if (_types.IsSame(target, type))
                return;

            target = type;
            SetChanged(mergePoint);
        }

        /// <summary>
        /// Gets what is known about a value that can have come from the current instruction or from elsewhere.
        /// </summary>
        /// <param name="mergePoint"></param>
        /// <param name="known">The type that the value has if it comes from elsewhere.</param>
        /// <param name="arriving">The type that the value has if it comes from here.</param>
        /// <returns></returns>
        VerificationType<TJvmType> MergeTypes(MergePoint mergePoint, VerificationType<TJvmType> known, VerificationType<TJvmType> arriving)
        {
            // Top: the value isn't used after the merge point, so it doesn't matter what it is
            if (_types.IsTop(known) || _types.IsSame(known, arriving))
                return known;

            // one is a boolean and the other one isn't
            if (_types.IsInt(known) && _types.IsInt(arriving))
                return _types.Int;

            var merged = known;
            var assignability = _types.GetAssignability(arriving, known);
            if (assignability == Assignability.NotAssignable)
            {
                if (mergePoint.IsDeclared)
                    throw CreateMismatchException(mergePoint, $"{_state.GetDisplayName(arriving)} is not assignable to {_state.GetDisplayName(known)}");

                merged = GetCommonType(known, arriving);
            }

            var isUnchecked = _types.IsUnchecked(known) || _types.IsUnchecked(arriving) || assignability == Assignability.Unchecked;
            return isUnchecked && _types.IsObject(merged) ? _types.AsUnchecked(merged) : merged;
        }

        /// <summary>
        /// Gets the type that two values have in common, neither of which can be used as the other one.
        /// </summary>
        /// <param name="known"></param>
        /// <param name="arriving"></param>
        /// <returns></returns>
        VerificationType<TJvmType> GetCommonType(VerificationType<TJvmType> known, VerificationType<TJvmType> arriving)
        {
            if (_types.IsObject(known) && _types.IsObject(arriving))
                return _types.GetCommonSuperclass(arriving, known);

            return _types.GetKind(known) == JvmTypeKind.Null && _types.IsObject(arriving) ? arriving : VerificationType<TJvmType>.Top;
        }

        /// <summary>
        /// Creates the exception for a type state that doesn't fit a merge point.
        /// </summary>
        /// <param name="mergePoint"></param>
        /// <param name="message"></param>
        /// <returns></returns>
        BytecodeVerificationException CreateMismatchException(MergePoint mergePoint, string message) =>
            _state.CreateException($"Inconsistent stackmap frames at branch target {_analysis.Code[mergePoint.InstructionIndex].Offset}: {message}");

    }

}
