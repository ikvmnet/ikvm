using System;
using System.Collections.Generic;

using IKVM.ByteCode;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.CodeAnalysis;

partial class BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// Verifies one instruction after the other (JVMS 4.10.1.9): that its operands have the right types and that it may be executed at all.
    /// Changes the type state to what is known after it, and merges that into the instructions that it branches to.
    /// </summary>
    sealed class InstructionVerifier
    {

        readonly BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> _verifier;
        readonly TJvmVerifierSystem _system;
        readonly ClassFile<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> _classFile;
        readonly VerificationTypeSystem<TJvmVerifierSystem, TJvmType> _types;
        readonly MethodAnalysis<TJvmType> _analysis;
        readonly TypeState _state;
        readonly TypeStateMerger _merger;

        /// <summary>
        /// The number of values on the operand stack when a subroutine is called, by the bytecode offset of its first instruction.
        /// </summary>
        readonly Dictionary<int, int> _subroutineStackCounts = [];

        /// <summary>
        /// The code of the method.
        /// </summary>
        JvmCode _code = null!;

        /// <summary>
        /// The type of the result of the method, which can be void.
        /// </summary>
        VerificationType<TJvmType> _returnType;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="verifier"></param>
        public InstructionVerifier(BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> verifier)
        {
            _verifier = verifier;
            _system = verifier._system;
            _classFile = verifier._classFile;
            _types = verifier.Types;
            _analysis = verifier._analysis;
            _state = verifier._state;
            _merger = verifier._merger;
        }

        /// <summary>
        /// Gets for each instruction ret which instruction it goes on with.
        /// </summary>
        public Dictionary<int, int> ReturnTargets { get; } = [];

        /// <summary>
        /// Prepares for another method.
        /// </summary>
        /// <param name="member"></param>
        public void Begin(TJvmMethod member)
        {
            _code = _verifier._code;
            _returnType = new(_verifier._linker.GetReturnType(member));
            _subroutineStackCounts.Clear();
            ReturnTargets.Clear();
        }

        /// <summary>
        /// Verifies the instruction that the type state belongs to.
        /// </summary>
        public void Verify()
        {
            ref readonly var instruction = ref _code[_state.InstructionIndex];
            if (InstructionSignature.Find(instruction.OpCode) is { } signature)
                ApplySignature(signature);
            else
                VerifyWithoutSignature(instruction);

            foreach (var target in _code.GetBranchTargets(_state.InstructionIndex))
                _merger.MergeInto(target);

            _state.HasTypes = instruction.CanFallThrough;
        }

        /// <summary>
        /// Pops the operands and pushes the result of an instruction that always has the same ones.
        /// </summary>
        /// <param name="signature"></param>
        void ApplySignature(InstructionSignature signature)
        {
            for (var i = signature.Operands.Length - 1; i >= 0; i--)
                _state.Pop(signature.Operands[i]);

            if (signature.Result != JvmTypeKind.Top)
                _state.Push(_types.GetType(signature.Result));
        }

        /// <summary>
        /// Verifies an instruction for which <see cref="InstructionSignature.Find"/> has no signature.
        /// </summary>
        /// <param name="instruction"></param>
        void VerifyWithoutSignature(in JvmInstruction instruction)
        {
            switch (instruction.OpCode)
            {
                case OpCode.Ldc:
                    _state.Push(GetConstantType(instruction));
                    break;

                case OpCode.Iload:
                    _state.Push(_state.GetLocal(instruction.LocalIndex, OperandKind.Int));
                    break;
                case OpCode.Lload:
                    _state.Push(_state.GetLocal(instruction.LocalIndex, OperandKind.Long));
                    break;
                case OpCode.Fload:
                    _state.Push(_state.GetLocal(instruction.LocalIndex, OperandKind.Float));
                    break;
                case OpCode.Dload:
                    _state.Push(_state.GetLocal(instruction.LocalIndex, OperandKind.Double));
                    break;
                case OpCode.Aload:
                    _state.Push(_state.GetLocal(instruction.LocalIndex, OperandKind.Object));
                    break;
                case OpCode.Istore:
                    _state.SetLocal(instruction.LocalIndex, _state.Pop(OperandKind.Int));
                    break;
                case OpCode.Lstore:
                    _state.SetLocal(instruction.LocalIndex, _state.Pop(OperandKind.Long));
                    break;
                case OpCode.Fstore:
                    _state.SetLocal(instruction.LocalIndex, _state.Pop(OperandKind.Float));
                    break;
                case OpCode.Dstore:
                    _state.SetLocal(instruction.LocalIndex, _state.Pop(OperandKind.Double));
                    break;
                case OpCode.Astore:
                    StoreReference(instruction.LocalIndex);
                    break;
                case OpCode.Iinc:
                    _state.GetLocal(instruction.LocalIndex, OperandKind.Int);
                    _state.SetLocal(instruction.LocalIndex, _types.Int);
                    break;

                case OpCode.Baload:
                    _state.Pop(OperandKind.Int);
                    _state.Push(_types.GetComponentKind(_state.Pop(OperandKind.ByteOrBooleanArray)) == ArrayComponentKind.Boolean ? _types.Boolean : _types.Int);
                    break;
                case OpCode.Aaload:
                    _state.Pop(OperandKind.Int);
                    _state.Push(_types.GetLoadedComponentType(_state.Pop(OperandKind.ReferenceArray)));
                    break;
                case OpCode.Bastore:
                    if (_types.GetComponentKind(_state.Peek(2)) == ArrayComponentKind.Boolean)
                        CheckStoredValue(_types.Boolean);

                    _state.Pop(OperandKind.Int);
                    _state.Pop(OperandKind.Int);
                    _state.Pop(OperandKind.ByteOrBooleanArray);
                    break;

                case >= OpCode.Pop and <= OpCode.Swap:
                    RearrangeStack(instruction.OpCode);
                    break;

                case OpCode.Jsr:
                    CallSubroutine(instruction);
                    break;
                case OpCode.Ret:
                    ReturnFromSubroutine(instruction.LocalIndex);
                    break;
                case >= OpCode.Ireturn and <= OpCode.Return:
                    Return(instruction.OpCode);
                    break;
                case OpCode.Athrow:
                    CheckOperand(0, _types.Throwable);
                    _state.Pop();
                    break;

                case >= OpCode.GetStatic and <= OpCode.PutField:
                    AccessField(instruction);
                    break;
                case OpCode.InvokeDynamic:
                    InvokeDynamically(instruction);
                    break;
                case >= OpCode.InvokeVirtual and <= OpCode.InvokeInterface:
                    Invoke(instruction);
                    break;

                case OpCode.New:
                    CreateObject();
                    break;
                case OpCode.Newarray:
                    _state.Pop(OperandKind.Int);
                    PushObject(_types.GetArrayType(_types.GetPrimitiveType(instruction.ComponentKind)));
                    break;
                case OpCode.Anewarray:
                    _state.Pop(OperandKind.Int);
                    PushObject(_types.GetArrayType(GetClass(instruction)));
                    break;
                case OpCode.Multianewarray:
                    for (var i = 0; i < instruction.DimensionCount; i++)
                        _state.Pop(OperandKind.Int);

                    PushObject(GetClass(instruction));
                    break;
                case OpCode.Checkcast:
                    _state.Pop(OperandKind.Object);
                    PushObject(GetClass(instruction));
                    break;

                case OpCode.MonitorEnter or OpCode.MonitorExit:
                    PopLockedObject();
                    break;

                default:
                    throw _state.CreateException(instruction.IsEndOfCode ? "Control flow falls through code end" : $"Bad instruction: {(byte)instruction.OpCode:x2}");
            }
        }

        /// <summary>
        /// Gets the class that an instruction names.
        /// </summary>
        /// <param name="instruction"></param>
        /// <returns></returns>
        TJvmType GetClass(in JvmInstruction instruction) => _classFile.GetConstantPoolClassType(instruction.ConstantIndex);

        /// <summary>
        /// Pushes an object of a class.
        /// </summary>
        /// <param name="type"></param>
        void PushObject(TJvmType type) => _state.Push(new VerificationType<TJvmType>(type));

        #region Operands

        /// <summary>
        /// Checks that an operand can be used as a type. If the class file only claims that it has the type, a conversion is recorded, which checks
        /// it before the instruction is executed.
        /// </summary>
        /// <param name="stackIndex">How many other operands are above it on the stack.</param>
        /// <param name="expected"></param>
        void CheckOperand(int stackIndex, VerificationType<TJvmType> expected)
        {
            var type = _state.Peek(stackIndex);
            var assignability = _types.GetAssignability(type, expected);
            if (assignability == Assignability.NotAssignable)
                throw _state.CreateException($"Bad type on operand stack: expected {_state.GetDisplayName(expected)}, found {_state.GetDisplayName(type)}");

            if (_types.IsObject(expected) && _types.IsObject(type) && (assignability == Assignability.Unchecked || _types.IsUnchecked(type)))
                _analysis.AddConversion(_state.InstructionIndex, new(stackIndex, expected));
        }

        /// <summary>
        /// Checks that the topmost value can be stored in a field or an array, or be returned. Where a boolean is expected any int is allowed, but
        /// only its lowest bit counts, so a conversion is recorded (bastore and putfield in JVMS 6.5).
        /// </summary>
        /// <param name="expected"></param>
        void CheckStoredValue(VerificationType<TJvmType> expected)
        {
            CheckOperand(0, expected);

            if (_types.GetKind(expected) == JvmTypeKind.Boolean && _types.GetKind(_state.Peek()) != JvmTypeKind.Boolean)
                _analysis.AddConversion(_state.InstructionIndex, new(0, expected));
        }

        /// <summary>
        /// Pops the object of monitorenter or monitorexit.
        /// </summary>
        void PopLockedObject()
        {
            var type = _state.Pop();

            // Java can lock an object before its constructor is called. In .NET there is no object yet, except for "this"
            if (!_types.IsObjectOrNull(type) && _types.GetKind(type) != JvmTypeKind.UninitializedThis)
                throw _state.CreateException($"Bad type on operand stack: expected an object, found {_state.GetDisplayName(type)}");
        }

        /// <summary>
        /// Pops a value into a local variable that astore names. This can also be an object whose constructor hasn't been called yet, or what
        /// jsr has pushed.
        /// </summary>
        /// <param name="localIndex"></param>
        void StoreReference(int localIndex)
        {
            var type = _state.Pop();
            if (!_types.IsReference(type) && _types.GetKind(type) != JvmTypeKind.ReturnAddress)
                throw _state.CreateException($"Bad type on operand stack: expected an object, found {_state.GetDisplayName(type)}");

            _state.SetLocal(localIndex, type);
        }

        /// <summary>
        /// Executes an instruction that only rearranges the values on the stack.
        /// </summary>
        /// <param name="opCode"></param>
        void RearrangeStack(OpCode opCode)
        {
            // this throws if the stack is empty
            _state.Peek(0);

            var stack = _state.Stack;
            if (_types.FindForm(opCode, stack) is not { } form)
                throw _state.CreateException("Bad type on operand stack: a value that can't be used, or half of a long or double");

            for (var i = 0; i < form.Popped.Length; i++)
                _state.Pop();

            foreach (var index in form.Pushed)
                _state.Push(stack[index]);
        }

        /// <summary>
        /// Gets the type of the value that ldc pushes.
        /// </summary>
        /// <param name="instruction"></param>
        /// <returns></returns>
        VerificationType<TJvmType> GetConstantType(in JvmInstruction instruction) => instruction.ConstantKind switch
        {
            ConstantKind.Integer => instruction.Int32Constant is 0 or 1 ? _types.Boolean : _types.Int,
            ConstantKind.Float => _types.Float,
            ConstantKind.Long => _types.Long,
            ConstantKind.Double => _types.Double,
            _ => new(GetResolvedConstantType(instruction.ConstantIndex)),
        };

        /// <summary>
        /// Gets the class of a constant that has to be resolved, such as a string or a class.
        /// </summary>
        /// <param name="constantIndex"></param>
        /// <returns></returns>
        TJvmType GetResolvedConstantType(int constantIndex) => _classFile.GetConstantPoolConstantType(constantIndex) switch
        {
            ConstantType.String => _system.TypeOfJavaLangString,
            ConstantType.Class => _system.TypeOfJavaLangClass,
            ConstantType.MethodHandle => _system.TypeOfJavaLangInvokeMethodHandle,
            ConstantType.MethodType => _system.TypeOfJavaLangInvokeMethodType,

            // any object, which Unsafe.defineAnonymousClass has put in the place of a string
            _ => _system.TypeOfJavaLangObject,
        };

        #endregion

        #region Fields

        /// <summary>
        /// Verifies the access to a field.
        /// </summary>
        /// <param name="instruction"></param>
        void AccessField(in JvmInstruction instruction)
        {
            var field = _classFile.GetFieldref((ushort)instruction.ConstantIndex);
            var type = new VerificationType<TJvmType>(_verifier.GetFieldType(field));
            _analysis.UsesAssertionStatus |= _classFile.IsDisabledAssertionStatus(field);

            var isStore = instruction.OpCode is OpCode.PutField or OpCode.PutStatic;
            if (isStore)
                CheckStoredValue(type);

            var hasObject = instruction.OpCode is OpCode.GetField or OpCode.PutField;
            if (hasObject)
                CheckFieldObject(field, isStore);

            if (isStore)
                _state.Pop();

            if (hasObject)
                _state.Pop();

            if (!isStore)
                _state.Push(_types.ToStackType(type));
        }

        /// <summary>
        /// Checks the object whose field is accessed.
        /// </summary>
        /// <param name="field"></param>
        /// <param name="isStore">Whether there is a value above the object on the stack, which will be stored in the field.</param>
        void CheckFieldObject(ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> field, bool isStore)
        {
            var type = field.GetClassType()!;
            if (_types.IsArray(type))
                throw _state.CreateException($"Bad type in constant pool: {_system.GetName(type)} has no fields");

            // a constructor may store into the fields of its own class before it calls another constructor (JVMS 4.9.2)
            var stackIndex = isStore ? 1 : 0;
            if (isStore && _types.GetKind(_state.Peek(stackIndex)) == JvmTypeKind.UninitializedThis && _system.IsSameType(type, _verifier._currentClass) && IsDeclaredByCurrentClass(field.GetField()))
                return;

            CheckOperand(stackIndex, _verifier.IsProtectedInOtherPackage(field.GetField(), type) ? _types.CurrentClass : new(type));
        }

        /// <summary>
        /// Gets whether the current class declares a field itself.
        /// </summary>
        /// <param name="field">The field, or <c>null</c> if there is none.</param>
        /// <returns></returns>
        bool IsDeclaredByCurrentClass(TJvmField? field) => field != null && _system.IsSameType(_verifier._linker.GetDeclaringType(field), _verifier._currentClass);

        #endregion

        #region Methods

        /// <summary>
        /// Verifies the call of a method.
        /// </summary>
        /// <param name="instruction"></param>
        void Invoke(in JvmInstruction instruction)
        {
            var method = _classFile.GetMethodref(instruction.ConstantIndex);
            var parameterTypes = method.GetArgTypes()!;
            if (instruction.OpCode == OpCode.InvokeInterface && instruction.InterfaceArgumentSize != 1 + _types.GetArgumentSize(parameterTypes))
                throw _state.CreateException("Inconsistent args count operand in invokeinterface");

            CheckArguments(parameterTypes);

            var isConstructor = method.Name == StringConstants.INIT;
            var hasObject = instruction.OpCode != OpCode.InvokeStatic;
            if (hasObject && !isConstructor)
                CheckMethodObject(method, instruction.OpCode);

            PopArguments(parameterTypes);
            if (isConstructor)
            {
                InitializeObject(method);
                return;
            }

            if (hasObject)
                _state.Pop();

            PushResult(_verifier.GetReturnType(method));
        }

        /// <summary>
        /// Verifies invokedynamic. It has arguments and a result, but no class and no object.
        /// </summary>
        /// <param name="instruction"></param>
        void InvokeDynamically(in JvmInstruction instruction)
        {
            var callSite = _classFile.GetInvokeDynamic(new((ushort)instruction.ConstantIndex));
            CheckArguments(callSite.GetArgTypes());
            PopArguments(callSite.GetArgTypes());
            PushResult(callSite.GetRetType());
        }

        /// <summary>
        /// Checks the arguments of a call. The last one is on top of the stack.
        /// </summary>
        /// <param name="types"></param>
        void CheckArguments(TJvmType[] types)
        {
            for (var i = 0; i < types.Length; i++)
                CheckOperand(types.Length - 1 - i, new(types[i]));
        }

        /// <summary>
        /// Pops the arguments of a call.
        /// </summary>
        /// <param name="types"></param>
        void PopArguments(TJvmType[] types)
        {
            for (var i = 0; i < types.Length; i++)
                _state.Pop();
        }

        /// <summary>
        /// Pushes the result of a call, if there is one.
        /// </summary>
        /// <param name="returnType"></param>
        void PushResult(TJvmType returnType)
        {
            if (_system.GetKind(returnType) != JvmTypeKind.Void)
                _state.Push(_types.ToStackType(new(returnType)));
        }

        /// <summary>
        /// Checks the object that a method is called on. The arguments are above it on the stack.
        /// </summary>
        /// <param name="method"></param>
        /// <param name="opCode"></param>
        void CheckMethodObject(ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> method, OpCode opCode)
        {
            var type = method.GetClassType()!;
            var stackIndex = method.GetArgTypes()!.Length;
            if (opCode == OpCode.InvokeSpecial)
            {
                CheckOperand(stackIndex, new(GetInvokeSpecialClass(type)));
                return;
            }

            // clone is protected in java.lang.Object, but arrays have a public one (JVMS 4.10.1.8)
            var isCloneOfArray = method.Name == StringConstants.CLONE && _types.IsArray(_state.Peek(stackIndex));
            CheckOperand(stackIndex, !isCloneOfArray && _verifier.IsProtectedInOtherPackage(method.GetMethod(), type) ? _types.CurrentClass : new(type));
        }

        /// <summary>
        /// Gets the class that an object must have so that invokespecial can call a method on it: the current one, or the one that lends it its
        /// access rights.
        /// </summary>
        /// <param name="type">The class that the method belongs to.</param>
        /// <returns></returns>
        TJvmType GetInvokeSpecialClass(TJvmType type)
        {
            if (CanInvokeSpecially(_verifier._currentClass, type))
                return _verifier._currentClass;

            if (CanInvokeSpecially(_verifier._hostClass, type))
                return _verifier._hostClass;

            throw _state.CreateException(_types.IsInterface(type)
                ? "Bad invokespecial instruction: interface method to invoke is not in a direct superinterface."
                : "Bad invokespecial instruction: current class isn't assignable to reference class.");
        }

        /// <summary>
        /// Gets whether a class can call the methods of another one with invokespecial: its own, those of its superclasses, and those of the
        /// interfaces that it names itself (JVMS 4.9.2).
        /// </summary>
        /// <param name="caller"></param>
        /// <param name="target"></param>
        /// <returns></returns>
        bool CanInvokeSpecially(TJvmType caller, TJvmType target)
        {
            if (_types.IsSameClass(caller, target) || _types.IsDirectSuperinterface(caller, target))
                return true;

            return !_types.IsInterface(target) && _types.GetClassAssignability(caller, target) != Assignability.NotAssignable;
        }

        #endregion

        #region Object creation

        /// <summary>
        /// Verifies the instruction new.
        /// </summary>
        void CreateObject()
        {
            // in a loop there may still be the last object of the same instruction, and the two would have the same type
            var type = _types.GetUninitialized(_state.InstructionIndex);
            foreach (var entry in _state.Stack)
                if (_types.IsSame(entry.Type, type))
                    throw _state.CreateException("The last object of this instruction is still uninitialized on the operand stack");

            for (var i = 0; _state.HasStoredUninitialized && i < _state.Locals.Length; i++)
                if (_types.IsSame(_state.Locals[i], type))
                    _state.SetLocal(i, VerificationType<TJvmType>.Top);

            _state.Push(type);
        }

        /// <summary>
        /// Verifies the call of a constructor, whose arguments have been popped already. Afterwards every copy of the reference to the object
        /// can be used.
        /// </summary>
        /// <param name="constructor"></param>
        void InitializeObject(ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constructor)
        {
            var uninitialized = _state.Pop();
            var initialized = GetInitializedType(constructor, uninitialized);
            var isThis = _types.GetKind(uninitialized) == JvmTypeKind.UninitializedThis;
            var initializedLocals = _analysis.InitializedLocals;
            var firstLocal = initializedLocals.Count;

            // if the constructor throws, the exception handlers can't use the object (ExceptionStackFrame in JVMS 4.10.1.9)
            for (var i = 0; _state.HasStoredUninitialized && i < _state.Locals.Length; i++)
            {
                if (!_types.IsSame(_state.Locals[i], uninitialized))
                    continue;

                initializedLocals.Add(new(_state.InstructionIndex, i, initialized, isThis));
                _state.SetLocal(i, VerificationType<TJvmType>.Top);
            }

            if (_state.HaveLocalsChanged)
                _merger.MergeIntoExceptionHandlers();

            for (var i = firstLocal; i < initializedLocals.Count; i++)
                _state.SetLocal(initializedLocals[i].LocalIndex, initialized);

            _state.ReplaceOnStack(uninitialized, initialized);
            if (isThis)
                _state.IsThisUninitialized = false;
        }

        /// <summary>
        /// Gets the type that an object has after a constructor has been called on it, and throws if it can't be called.
        /// </summary>
        /// <param name="constructor"></param>
        /// <param name="uninitialized">The type of the object before.</param>
        /// <returns></returns>
        VerificationType<TJvmType> GetInitializedType(ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constructor, VerificationType<TJvmType> uninitialized)
        {
            var type = constructor.GetClassType()!;
            switch (_types.GetKind(uninitialized))
            {
                case JvmTypeKind.UninitializedThis:
                    if (!_types.IsSameClass(type, _verifier._currentClass) && !IsSuperclass(type))
                        throw _state.CreateException("Bad <init> method call: it is neither one of this class nor of its superclass");

                    return _types.CurrentClass;

                case JvmTypeKind.Uninitialized:
                    if (!_types.IsSameClass(type, GetClass(_code[_types.GetInstruction(uninitialized)])))
                        throw _state.CreateException("Call to wrong <init> method");

                    if (_verifier.IsProtectedInOtherPackage(constructor.GetMethod(), type))
                        throw _state.CreateException("Bad access to protected <init> method");

                    return new(type);

                default:
                    throw _state.CreateException($"Bad operand type when invoking <init>: {_state.GetDisplayName(uninitialized)}");
            }
        }

        /// <summary>
        /// Gets whether a class is the superclass of the current one.
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        bool IsSuperclass(TJvmType type) => _system.GetBaseType(_verifier._currentClass) is var superclass && !_system.IsNil(superclass) && _types.IsSameClass(type, superclass);

        #endregion

        #region Returns and subroutines

        /// <summary>
        /// Verifies a return from the method.
        /// </summary>
        /// <param name="opCode"></param>
        void Return(OpCode opCode)
        {
            if (_state.IsThisUninitialized && _verifier._method.IsConstructor)
                throw _state.CreateException("Constructor must call super() or this() before return");

            var kind = _types.GetKind(_returnType);
            if (opCode == OpCode.Return)
            {
                if (kind != JvmTypeKind.Void)
                    throw _state.CreateException("Method expects a return value");

                return;
            }

            if (kind == JvmTypeKind.Void)
                throw _state.CreateException("Method does not expect a return value");

            var isRightInstruction = opCode switch
            {
                OpCode.Ireturn => _types.IsInt(_returnType),
                OpCode.Lreturn => kind == JvmTypeKind.Long,
                OpCode.Freturn => kind == JvmTypeKind.Float,
                OpCode.Dreturn => kind == JvmTypeKind.Double,
                _ => kind == JvmTypeKind.Object,
            };

            if (!isRightInstruction)
                throw _state.CreateException($"Bad return type: the method returns {_state.GetDisplayName(_returnType)}");

            CheckStoredValue(_returnType);
            _state.Pop();
        }

        /// <summary>
        /// Verifies jsr. A subroutine must always be called with the same number of values on the stack.
        /// </summary>
        /// <param name="instruction"></param>
        void CallSubroutine(in JvmInstruction instruction)
        {
            int subroutine = _code[instruction.BranchTarget].Offset;
            if (!_subroutineStackCounts.TryGetValue(subroutine, out var count))
                _subroutineStackCounts.Add(subroutine, count = _state.Stack.Count);

            if (count != _state.Stack.Count)
                throw _state.CreateException($"Inconsistent stack height {_state.Stack.Count} != {count}");

            _state.Push(_types.GetReturnAddress(instruction.SubroutineReturnTarget));
        }

        /// <summary>
        /// Verifies ret.
        /// </summary>
        /// <param name="localIndex"></param>
        void ReturnFromSubroutine(int localIndex)
        {
            // without a target the address comes from a jsr whose subroutine calls itself
            var address = _state.Locals[localIndex];
            var target = _types.GetKind(address) == JvmTypeKind.ReturnAddress ? _types.GetInstruction(address) : 0;
            if (target == 0)
                throw _state.CreateException($"Bad local variable type: expected a return address in local variable {localIndex}, found {_state.GetDisplayName(address)}");

            ReturnTargets[_state.InstructionIndex] = target;
            _merger.MergeInto(target);
        }

        #endregion

    }

}
