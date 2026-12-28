using System;

using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

partial class BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// The type state (JVMS 4.10.1.4) at the instruction that is being verified: the types of the values in the local variables and on the
    /// operand stack. Its methods throw if the instruction can't work with what is there.
    /// </summary>
    sealed class TypeState : IDisposable
    {

        readonly BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> _verifier;
        readonly VerificationTypeSystem<TJvmVerifierSystem, TJvmType> _types;
        readonly ArrayBuilder<VerificationType<TJvmType>> _locals = new();

        /// <summary>
        /// The values that <see cref="ReplaceOnStack"/> has popped and has to push again.
        /// </summary>
        readonly ArrayBuilder<OperandStackEntry<TJvmType>> _popped = new();

        /// <summary>
        /// The types of the parameters, without the object of an instance method.
        /// </summary>
        TJvmType[] _parameterTypes = [];

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="verifier"></param>
        public TypeState(BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> verifier)
        {
            _verifier = verifier;
            _types = verifier.Types;
        }

        /// <summary>
        /// Gets or sets the index of the instruction.
        /// </summary>
        public int InstructionIndex { get; set; }

        /// <summary>
        /// Gets or sets whether the types before the instruction are known. After a goto or a return they aren't, until the next merge point
        /// (afterGoto in JVMS 4.10.1.6).
        /// </summary>
        public bool HasTypes { get; set; }

        /// <summary>
        /// Gets whether the instruction can be executed, provided that its types are known. After a merge point that is unreachable
        /// (<see cref="MergePoint.IsUnreachable"/>) it can't, but the code there has to be correct all the same.
        /// </summary>
        public bool IsReachable { get; private set; }

        /// <summary>
        /// Gets or sets whether this is a constructor that hasn't called another constructor yet.
        /// </summary>
        public bool IsThisUninitialized { get; set; }

        /// <summary>
        /// Gets or sets whether the types of the local variables have changed since they were last merged into the exception handlers.
        /// </summary>
        public bool HaveLocalsChanged { get; set; }

        /// <summary>
        /// Gets or sets whether an object whose constructor hasn't been called yet has ever been in a local variable of the method. Java compilers
        /// don't store one, so usually it isn't necessary to look for it. In a constructor it is "this".
        /// </summary>
        public bool HasStoredUninitialized { get; set; }

        /// <summary>
        /// Gets the types of the local variables.
        /// </summary>
        public ReadOnlySpan<VerificationType<TJvmType>> Locals => _locals.AsSpan();

        /// <summary>
        /// Gets the operand stack.
        /// </summary>
        public OperandStack<TJvmType> Stack { get; private set; }

        /// <summary>
        /// Prepares for another method.
        /// </summary>
        /// <param name="member"></param>
        public void Begin(TJvmMethod member)
        {
            _parameterTypes = _verifier._linker.GetParameters(member);
            HasStoredUninitialized = _verifier.HasUninitializedThis;
        }

        /// <summary>
        /// Goes to the beginning of the method, where the local variables hold the arguments.
        /// </summary>
        public void SetToMethodEntry()
        {
            InstructionIndex = 0;
            HasTypes = true;
            IsReachable = true;
            IsThisUninitialized = _verifier.HasUninitializedThis;
            HaveLocalsChanged = false;
            Stack = _verifier._analysis.EmptyStack;
            ClearLocals();

            var localIndex = 0;
            if (!_verifier._method.IsStatic)
                AddArgument(IsThisUninitialized ? _types.UninitializedThis : _types.CurrentClass, ref localIndex);

            foreach (var type in _parameterTypes)
                AddArgument(_types.ToComputationalType(new(type)), ref localIndex);
        }

        /// <summary>
        /// Puts an argument into the next local variables.
        /// </summary>
        /// <param name="type"></param>
        /// <param name="localIndex">The first one that is free.</param>
        void AddArgument(VerificationType<TJvmType> type, ref int localIndex)
        {
            if (localIndex + _types.GetSize(type) > _locals.Count)
                throw CreateException("Arguments can't fit into locals");

            _locals[localIndex] = type;
            localIndex += _types.GetSize(type);
        }

        /// <summary>
        /// Goes to a merge point and takes over what is known there.
        /// </summary>
        /// <param name="mergePoint"></param>
        public void SetToMergePoint(MergePoint mergePoint)
        {
            HasTypes = true;
            IsReachable = !mergePoint.IsUnreachable;
            IsThisUninitialized = mergePoint.IsThisUninitialized;
            HaveLocalsChanged = true;

            ClearLocals();
            _verifier._analysis.GetLocals(mergePoint).CopyTo(_locals.AsSpan());

            Stack = _verifier._analysis.EmptyStack;
            foreach (var type in _verifier._analysis.GetStack(mergePoint))
                Stack = Stack.Push(new(type, OperandStackEntry<TJvmType>.UnknownProducer), _types.GetSize(type));
        }

        /// <summary>
        /// Lets no local variable have a value.
        /// </summary>
        void ClearLocals()
        {
            _locals.Clear();
            _locals.AddDefault(_verifier._method.CodeAttribute.MaxLocals);
        }

        /// <summary>
        /// Returns the rented arrays to the pool. The object can still be used.
        /// </summary>
        public void Dispose()
        {
            _locals.Dispose();
            _popped.Dispose();
        }

        #region Operand stack

        /// <summary>
        /// Pushes a value that the instruction makes.
        /// </summary>
        /// <param name="type"></param>
        public void Push(VerificationType<TJvmType> type) => Push(new OperandStackEntry<TJvmType>(type, InstructionIndex));

        /// <summary>
        /// Pushes a value that was on the stack before.
        /// </summary>
        /// <param name="entry"></param>
        public void Push(in OperandStackEntry<TJvmType> entry)
        {
            var size = _types.GetSize(entry.Type);
            if (Stack.Depth + size > _verifier._method.CodeAttribute.MaxStack)
                throw CreateException("Operand stack overflow");

            Stack = Stack.Push(entry, size);
        }

        /// <summary>
        /// Pops a value and returns its type.
        /// </summary>
        /// <returns></returns>
        public VerificationType<TJvmType> Pop()
        {
            var type = Peek();
            Stack = Stack.Pop();
            return type;
        }

        /// <summary>
        /// Pops a value and throws if it isn't what the instruction needs.
        /// </summary>
        /// <param name="kind"></param>
        /// <returns></returns>
        public VerificationType<TJvmType> Pop(OperandKind kind)
        {
            var type = Pop();
            if (!IsOperandOfKind(type, kind))
                throw CreateException($"Bad type on operand stack: expected {GetDisplayName(kind)}, found {GetDisplayName(type)}");

            return type;
        }

        /// <summary>
        /// Gets the type of a value on the stack.
        /// </summary>
        /// <param name="index">How many other values are above it.</param>
        /// <returns></returns>
        public VerificationType<TJvmType> Peek(int index = 0)
        {
            if (index >= Stack.Count)
                throw CreateException("Operand stack underflow");

            return Stack[index].Type;
        }

        /// <summary>
        /// Gets whether an instruction that needs a kind of operand can work with a value.
        /// </summary>
        /// <param name="type"></param>
        /// <param name="kind"></param>
        /// <returns></returns>
        bool IsOperandOfKind(VerificationType<TJvmType> type, OperandKind kind) => kind switch
        {
            OperandKind.Int => _types.IsInt(type),
            OperandKind.Long => _types.GetKind(type) == JvmTypeKind.Long,
            OperandKind.Float => _types.GetKind(type) == JvmTypeKind.Float,
            OperandKind.Double => _types.GetKind(type) == JvmTypeKind.Double,
            OperandKind.Object => _types.IsObjectOrNull(type),
            _ => _types.GetKind(type) == JvmTypeKind.Null || IsArrayOfKind(_types.GetComponentKind(type), kind),
        };

        /// <summary>
        /// Gets whether an instruction that needs a kind of array can work with one that has certain components.
        /// </summary>
        /// <param name="componentKind"></param>
        /// <param name="kind"></param>
        /// <returns></returns>
        static bool IsArrayOfKind(ArrayComponentKind componentKind, OperandKind kind) => kind switch
        {
            OperandKind.IntArray => componentKind == ArrayComponentKind.Int,
            OperandKind.LongArray => componentKind == ArrayComponentKind.Long,
            OperandKind.FloatArray => componentKind == ArrayComponentKind.Float,
            OperandKind.DoubleArray => componentKind == ArrayComponentKind.Double,
            OperandKind.ByteOrBooleanArray => componentKind is ArrayComponentKind.Byte or ArrayComponentKind.Boolean,
            OperandKind.CharArray => componentKind == ArrayComponentKind.Char,
            OperandKind.ShortArray => componentKind == ArrayComponentKind.Short,
            OperandKind.ReferenceArray => componentKind == ArrayComponentKind.Reference,
            _ => componentKind != ArrayComponentKind.None,
        };

        /// <summary>
        /// Replaces the type of all values on the stack that have it.
        /// </summary>
        /// <param name="type"></param>
        /// <param name="replacement"></param>
        public void ReplaceOnStack(VerificationType<TJvmType> type, VerificationType<TJvmType> replacement)
        {
            // everything down to the deepest value with the type has to be pushed again
            var deepest = 0;
            _popped.Clear();
            foreach (var entry in Stack)
            {
                _popped.Add(entry);
                if (_types.IsSame(entry.Type, type))
                    deepest = _popped.Count;
            }

            Stack = Stack.Pop(deepest);
            for (var i = deepest - 1; i >= 0; i--)
                Push(_types.IsSame(_popped[i].Type, type) ? new OperandStackEntry<TJvmType>(replacement, InstructionIndex) : _popped[i]);
        }

        #endregion

        #region Local variables

        /// <summary>
        /// Gets the types of the local variables up to the last one that has a value.
        /// </summary>
        public ReadOnlySpan<VerificationType<TJvmType>> UsedLocals
        {
            get
            {
                var locals = Locals;
                var count = locals.Length;
                while (count > 0 && _types.IsTop(locals[count - 1]))
                    count--;

                return locals.Slice(0, count);
            }
        }

        /// <summary>
        /// Gets the type of the value in a local variable, and throws if it isn't what the instruction needs.
        /// </summary>
        /// <param name="index"></param>
        /// <param name="kind"></param>
        /// <returns></returns>
        public VerificationType<TJvmType> GetLocal(int index, OperandKind kind)
        {
            var type = _locals[index];

            // aload also loads an object whose constructor hasn't been called yet
            if (kind == OperandKind.Object ? !_types.IsReference(type) : !IsOperandOfKind(type, kind))
                throw CreateException($"Bad local variable type: expected {GetDisplayName(kind)} in local variable {index}, found {GetDisplayName(type)}");

            return type;
        }

        /// <summary>
        /// Stores a value in a local variable. What other values used the same variables is lost.
        /// </summary>
        /// <param name="index"></param>
        /// <param name="type"></param>
        public void SetLocal(int index, VerificationType<TJvmType> type)
        {
            if (_types.IsSame(_locals[index], type))
                return;

            // the second half of a long or a double is overwritten, so its first half can't be used any more
            if (index > 0 && _types.IsCategory2(_locals[index - 1]))
                _locals[index - 1] = VerificationType<TJvmType>.Top;

            if (_types.IsCategory2(type))
                _locals[index + 1] = VerificationType<TJvmType>.Top;

            _locals[index] = type;
            HaveLocalsChanged = true;
            HasStoredUninitialized |= _types.IsUninitialized(type);
        }

        #endregion

        #region Errors

        /// <summary>
        /// Creates the exception for an error in the instruction.
        /// </summary>
        /// <param name="message"></param>
        /// <returns></returns>
        public BytecodeVerificationException CreateException(string message) => new(_verifier._code[InstructionIndex].Offset, message);

        /// <summary>
        /// Gets how an error message names a type.
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        public string GetDisplayName(VerificationType<TJvmType> type) => _types.GetKind(type) == JvmTypeKind.Uninitialized
            ? $"uninitialized({_verifier._code[_types.GetInstruction(type)].Offset})"
            : _types.GetDisplayName(type);

        /// <summary>
        /// Gets how an error message names a kind of operand.
        /// </summary>
        /// <param name="kind"></param>
        /// <returns></returns>
        static string GetDisplayName(OperandKind kind) => kind switch
        {
            OperandKind.Int => "int",
            OperandKind.Long => "long",
            OperandKind.Float => "float",
            OperandKind.Double => "double",
            OperandKind.Object => "an object",
            OperandKind.IntArray => "int[]",
            OperandKind.LongArray => "long[]",
            OperandKind.FloatArray => "float[]",
            OperandKind.DoubleArray => "double[]",
            OperandKind.ByteOrBooleanArray => "byte[] or boolean[]",
            OperandKind.CharArray => "char[]",
            OperandKind.ShortArray => "short[]",
            OperandKind.ReferenceArray => "an array of objects",
            _ => "an array",
        };

        #endregion

    }

}
