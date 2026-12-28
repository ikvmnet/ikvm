using IKVM.ByteCode;
using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.CodeAnalysis;

partial class BytecodeVerifier<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// Pops the operands and pushes the result of an instruction that always has the same ones.
    /// </summary>
    /// <param name="signature"></param>
    void ApplySignature(InstructionSignature signature)
    {
        for (var i = signature.Operands.Length - 1; i >= 0; i--)
            Pop(signature.Operands[i]);

        if (signature.Result != JvmTypeKind.Top)
            Push(_types.GetType(signature.Result));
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
                Push(GetConstantType(instruction));
                break;

            case OpCode.Iload:
                Load(instruction.LocalIndex, OperandKind.Int);
                break;
            case OpCode.Lload:
                Load(instruction.LocalIndex, OperandKind.Long);
                break;
            case OpCode.Fload:
                Load(instruction.LocalIndex, OperandKind.Float);
                break;
            case OpCode.Dload:
                Load(instruction.LocalIndex, OperandKind.Double);
                break;
            case OpCode.Aload:
                Load(instruction.LocalIndex, OperandKind.Object);
                break;
            case OpCode.Istore:
                Store(instruction.LocalIndex, Pop(OperandKind.Int));
                break;
            case OpCode.Lstore:
                Store(instruction.LocalIndex, Pop(OperandKind.Long));
                break;
            case OpCode.Fstore:
                Store(instruction.LocalIndex, Pop(OperandKind.Float));
                break;
            case OpCode.Dstore:
                Store(instruction.LocalIndex, Pop(OperandKind.Double));
                break;
            case OpCode.Astore:
                StoreReference(instruction.LocalIndex);
                break;
            case OpCode.Iinc:
                Increment(instruction.LocalIndex);
                break;

            case OpCode.Baload:
                Pop(OperandKind.Int);
                Push(_types.GetComponentKind(Pop(OperandKind.ByteOrBooleanArray)) == ArrayComponentKind.Boolean ? _types.Boolean : _types.Int);
                break;
            case OpCode.Aaload:
                Pop(OperandKind.Int);
                Push(_types.GetLoadedComponentType(Pop(OperandKind.ReferenceArray)));
                break;
            case OpCode.Bastore:
                if (_types.GetComponentKind(Peek(2).Type) == ArrayComponentKind.Boolean)
                    CheckStoredValue(_types.Boolean);

                Pop(OperandKind.Int);
                Pop(OperandKind.Int);
                Pop(OperandKind.ByteOrBooleanArray);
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
                Pop();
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
                Pop(OperandKind.Int);
                PushObject(_types.GetArrayType(_types.GetPrimitiveType(instruction.ComponentKind)));
                break;
            case OpCode.Anewarray:
                Pop(OperandKind.Int);
                PushObject(_types.GetArrayType(GetClass(instruction)));
                break;
            case OpCode.Multianewarray:
                for (var i = 0; i < instruction.DimensionCount; i++)
                    Pop(OperandKind.Int);

                PushObject(GetClass(instruction));
                break;
            case OpCode.Checkcast:
                Pop(OperandKind.Object);
                PushObject(GetClass(instruction));
                break;

            case OpCode.MonitorEnter or OpCode.MonitorExit:
                PopLockedObject();
                break;

            default:
                throw CreateException(instruction.IsEndOfCode ? "Control flow falls through code end" : $"Bad instruction: {(byte)instruction.OpCode:x2}");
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
    void PushObject(TJvmType type) => Push(_types.GetVerificationType(type));

    #region Operands

    /// <summary>
    /// Checks that an operand can be used as a type. If the class file only claims that it has the type, a conversion is recorded, which checks
    /// it before the instruction is executed.
    /// </summary>
    /// <param name="stackIndex">How many other operands are above it on the stack.</param>
    /// <param name="expected"></param>
    void CheckOperand(int stackIndex, VerificationType<TJvmType> expected)
    {
        var type = Peek(stackIndex).Type;
        var assignability = _types.GetAssignability(type, expected);
        if (assignability == Assignability.NotAssignable)
            throw CreateException($"Bad type on operand stack: expected {GetDisplayName(expected)}, found {GetDisplayName(type)}");

        if (expected.IsObject && type.IsObject && (assignability == Assignability.Unchecked || type.IsUnchecked))
            _analysis.AddConversion(_index, new(stackIndex, expected));
    }

    /// <summary>
    /// Checks that the topmost value can be stored in a field or an array, or be returned. Where a boolean is expected any int is allowed, but
    /// only its lowest bit counts, so a conversion is recorded (bastore and putfield in JVMS 6.5).
    /// </summary>
    /// <param name="expected"></param>
    void CheckStoredValue(VerificationType<TJvmType> expected)
    {
        CheckOperand(0, expected);

        if (expected.Kind == JvmTypeKind.Boolean && Peek().Type.Kind != JvmTypeKind.Boolean)
            _analysis.AddConversion(_index, new(0, expected));
    }

    /// <summary>
    /// Pops the object of monitorenter or monitorexit.
    /// </summary>
    void PopLockedObject()
    {
        var type = Pop();

        // Java can lock an object before its constructor is called. In .NET there is no object yet, except for "this"
        if (!type.IsObjectOrNull && type.Kind != JvmTypeKind.UninitializedThis)
            throw CreateException($"Bad type on operand stack: expected an object, found {GetDisplayName(type)}");
    }

    /// <summary>
    /// Pops a value into a local variable that astore names. This can also be an object whose constructor hasn't been called yet, or what
    /// jsr has pushed.
    /// </summary>
    /// <param name="localIndex"></param>
    void StoreReference(int localIndex)
    {
        var type = Pop();
        if (!type.IsReference && type.Kind != JvmTypeKind.ReturnAddress)
            throw CreateException($"Bad type on operand stack: expected an object, found {GetDisplayName(type)}");

        Store(localIndex, type);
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
        _ => _types.GetVerificationType(GetResolvedConstantType(instruction.ConstantIndex)),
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

}
