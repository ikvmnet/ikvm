using System.Diagnostics;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// An instruction of the Java Virtual Machine in a canonical form that doesn't depend on how it was encoded.
/// </summary>
/// <remarks>
/// <para>
/// All encodings of an operation have the same opcode here. iload_1 and wide iload are <see cref="OpCode.Iload"/>, goto_w is
/// <see cref="OpCode.Goto"/>, and tableswitch is <see cref="OpCode.LookupSwitch"/>. Every instruction that pushes a constant other than null is
/// <see cref="OpCode.Ldc"/>, for example iconst_1, sipush and ldc2_w. Instructions refer to each other by their index in
/// <see cref="JvmCode"/>, not by their bytecode offset.
/// </para>
/// <para>
/// The fields are ordered by their size, so that an instruction takes 16 bytes.
/// </para>
/// </remarks>
readonly record struct JvmInstruction
{

    /// <summary>
    /// The opcode of the element after the last instruction. No class file contains it, because the JVM specification reserves it for
    /// implementations (impdep2, JVMS 6.2).
    /// </summary>
    const OpCode EndOfCode = (OpCode)0xff;

    /// <summary>
    /// The second operand, or a constant of 64 bits.
    /// </summary>
    readonly long _secondOperand;

    /// <summary>
    /// The first operand. Its meaning depends on the opcode, so it is only read through the properties below.
    /// </summary>
    readonly int _operand;

    /// <summary>
    /// The value of <see cref="Offset"/>. It fits, because the code of a method has less than 65,536 bytes (JVMS 4.7.3).
    /// </summary>
    readonly ushort _offset;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="offset"></param>
    /// <param name="operand"></param>
    /// <param name="secondOperand"></param>
    /// <param name="constantKind"></param>
    JvmInstruction(OpCode opCode, BytecodeOffset offset, int operand = 0, long secondOperand = 0, ConstantKind constantKind = ConstantKind.Unknown)
    {
        OpCode = opCode;
        ConstantKind = constantKind;
        _offset = (ushort)offset.Value;
        _operand = operand;
        _secondOperand = secondOperand;
    }

    #region Creation

    /// <summary>
    /// Creates an instruction without operands.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="offset"></param>
    /// <returns></returns>
    public static JvmInstruction Create(OpCode opCode, BytecodeOffset offset) => new(opCode, offset);

    /// <summary>
    /// Creates the element after the last instruction of a method, so that the following instruction can always be looked at.
    /// </summary>
    /// <param name="offset"></param>
    /// <returns></returns>
    public static JvmInstruction CreateEndOfCode(BytecodeOffset offset) => new(EndOfCode, offset);

    /// <summary>
    /// Creates an instruction that pushes an int.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="value"></param>
    /// <returns></returns>
    public static JvmInstruction CreateInt32Constant(BytecodeOffset offset, int value) => new(OpCode.Ldc, offset, operand: value, constantKind: ConstantKind.Integer);

    /// <summary>
    /// Creates an instruction that pushes a float.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="bits">The bits of the float, because the value alone doesn't distinguish all NaNs.</param>
    /// <returns></returns>
    public static JvmInstruction CreateSingleConstant(BytecodeOffset offset, int bits) => new(OpCode.Ldc, offset, operand: bits, constantKind: ConstantKind.Float);

    /// <summary>
    /// Creates an instruction that pushes a long.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="value"></param>
    /// <returns></returns>
    public static JvmInstruction CreateInt64Constant(BytecodeOffset offset, long value) => new(OpCode.Ldc, offset, secondOperand: value, constantKind: ConstantKind.Long);

    /// <summary>
    /// Creates an instruction that pushes a double.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="bits">The bits of the double.</param>
    /// <returns></returns>
    public static JvmInstruction CreateDoubleConstant(BytecodeOffset offset, long bits) => new(OpCode.Ldc, offset, secondOperand: bits, constantKind: ConstantKind.Double);

    /// <summary>
    /// Creates an instruction that pushes a constant which still has to be resolved, such as a class, a string or a dynamic constant.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="constant"></param>
    /// <returns></returns>
    public static JvmInstruction CreateUnresolvedConstant(BytecodeOffset offset, ConstantHandle constant) => CreateSymbolicReference(OpCode.Ldc, offset, constant);

    /// <summary>
    /// Creates an instruction that loads or stores a local variable, or ret.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="offset"></param>
    /// <param name="localIndex"></param>
    /// <returns></returns>
    public static JvmInstruction CreateLocalAccess(OpCode opCode, BytecodeOffset offset, int localIndex) => new(opCode, offset, operand: localIndex);

    /// <summary>
    /// Creates iinc.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="localIndex"></param>
    /// <param name="increment"></param>
    /// <returns></returns>
    public static JvmInstruction CreateIncrement(BytecodeOffset offset, int localIndex, int increment) => new(OpCode.Iinc, offset, operand: localIndex, secondOperand: increment);

    /// <summary>
    /// Creates a branch with a single target.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="offset"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    public static JvmInstruction CreateBranch(OpCode opCode, BytecodeOffset offset, int target) => new(opCode, offset, operand: target);

    /// <summary>
    /// Creates jsr for a subroutine that returns.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="target">The index of the first instruction of the subroutine.</param>
    /// <param name="returnTarget">The index of the instruction that the subroutine returns to.</param>
    /// <returns></returns>
    public static JvmInstruction CreateSubroutineCall(BytecodeOffset offset, int target, int returnTarget) => new(OpCode.Jsr, offset, operand: target, secondOperand: returnTarget);

    /// <summary>
    /// Creates a switch. The cases are stored in <see cref="JvmCode"/>.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="firstTarget">The index of the default target. The cases follow it.</param>
    /// <param name="caseCount">The number of cases, without the default.</param>
    /// <returns></returns>
    public static JvmInstruction CreateSwitch(BytecodeOffset offset, int firstTarget, int caseCount) => new(OpCode.LookupSwitch, offset, operand: firstTarget, secondOperand: caseCount);

    /// <summary>
    /// Creates an instruction that refers to a class, a field, a method or a call site in the constant pool.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="offset"></param>
    /// <param name="constant"></param>
    /// <param name="secondOperand">The number of dimensions of multianewarray, or the count operand of invokeinterface.</param>
    /// <returns></returns>
    public static JvmInstruction CreateSymbolicReference(OpCode opCode, BytecodeOffset offset, ConstantHandle constant, int secondOperand = 0) => new(opCode, offset, constant.Slot, secondOperand, constant.Kind);

    /// <summary>
    /// Creates newarray.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="componentKind"></param>
    /// <returns></returns>
    public static JvmInstruction CreateNewArray(BytecodeOffset offset, ArrayComponentKind componentKind) => new(OpCode.Newarray, offset, operand: (int)componentKind);

    /// <summary>
    /// Gets the same branch with another target.
    /// </summary>
    /// <param name="target"></param>
    /// <returns></returns>
    public JvmInstruction WithBranchTarget(int target)
    {
        Debug.Assert(IsBranch);
        return new(OpCode, Offset, target, _secondOperand, ConstantKind);
    }

    #endregion

    #region Properties of all instructions

    /// <summary>
    /// The operation.
    /// </summary>
    public readonly OpCode OpCode;

    /// <summary>
    /// Gets the offset in the Code attribute at which the instruction starts.
    /// </summary>
    public BytecodeOffset Offset => new(_offset);

    /// <summary>
    /// Gets whether this is the element after the last instruction, which must never be executed.
    /// </summary>
    public bool IsEndOfCode => OpCode == EndOfCode;

    /// <summary>
    /// Gets whether the following instruction can be executed after this one, because it isn't an unconditional branch, a return or a throw.
    /// </summary>
    public bool CanFallThrough => OpCode is not (EndOfCode or OpCode.Goto or OpCode.Jsr or OpCode.Ret or OpCode.Athrow or OpCode.LookupSwitch) && !IsReturn;

    /// <summary>
    /// Gets whether the instruction only works with constants, local variables and the operand stack. Such an instruction can't throw, and
    /// no other code can observe when it is executed.
    /// </summary>
    public bool AffectsOnlyFrame => OpCode switch
    {
        OpCode.Nop or OpCode.AconstNull => true,
        OpCode.Ldc => IsNumericConstant,
        OpCode.Idiv or OpCode.Ldiv or OpCode.Irem or OpCode.Lrem => false,      // throw for a divisor of 0
        >= OpCode.Pop and <= OpCode.Dcmpg => true,
        _ => LoadsLocal || StoresLocal,
    };

    #endregion

    #region Constants

    /// <summary>
    /// The kind of the constant that <see cref="OpCode.Ldc"/> pushes or another instruction refers to, or <see cref="ConstantKind.Unknown"/> if there is
    /// none.
    /// </summary>
    public readonly ConstantKind ConstantKind;

    /// <summary>
    /// Gets whether the instruction pushes a constant number.
    /// </summary>
    public bool IsNumericConstant => ConstantKind is ConstantKind.Integer or ConstantKind.Float or ConstantKind.Long or ConstantKind.Double;

    /// <summary>
    /// Gets whether the instruction pushes the java.lang.Class of a class, as <c>C.class</c> does. The kind of its constant alone doesn't say that, because
    /// checkcast, new and others also refer to a class.
    /// </summary>
    public bool IsClassConstant => OpCode == OpCode.Ldc && ConstantKind == ConstantKind.Class;

    /// <summary>
    /// Gets the int that the instruction pushes, or null if it does something else.
    /// </summary>
    public int? Int32Constant => ConstantKind == ConstantKind.Integer ? _operand : null;

    /// <summary>
    /// Gets the long that the instruction pushes, or null if it does something else.
    /// </summary>
    public long? Int64Constant => ConstantKind == ConstantKind.Long ? _secondOperand : null;

    /// <summary>
    /// Gets the bits of the float that the instruction pushes.
    /// </summary>
    public int SingleConstantBits => GetOperandIf(ConstantKind == ConstantKind.Float);

    /// <summary>
    /// Gets the bits of the double that the instruction pushes.
    /// </summary>
    public long DoubleConstantBits => GetSecondOperandIf(ConstantKind == ConstantKind.Double);

    /// <summary>
    /// Gets the constant that the instruction refers to. A number has none, because its value is in the instruction.
    /// </summary>
    public ConstantHandle Constant
    {
        get
        {
            AssertOperand(ConstantKind != ConstantKind.Unknown && !IsNumericConstant);
            return new(ConstantKind, (ushort)_operand);
        }
    }

    /// <summary>
    /// Gets the class that the instruction refers to.
    /// </summary>
    public ClassConstantHandle Class
    {
        get
        {
            AssertOperand(ConstantKind == ConstantKind.Class);
            return new((ushort)_operand);
        }
    }

    /// <summary>
    /// Gets the field that the instruction refers to.
    /// </summary>
    public FieldrefConstantHandle Field
    {
        get
        {
            AssertOperand(ConstantKind == ConstantKind.Fieldref);
            return new((ushort)_operand);
        }
    }

    /// <summary>
    /// Gets the method that the instruction refers to. It can belong to a class or to an interface.
    /// </summary>
    public RefConstantHandle Method
    {
        get
        {
            AssertOperand(ConstantKind is ConstantKind.Methodref or ConstantKind.InterfaceMethodref);
            return new(ConstantKind, (ushort)_operand);
        }
    }

    /// <summary>
    /// Gets the call site that the instruction refers to.
    /// </summary>
    public InvokeDynamicConstantHandle CallSite => new((ushort)GetOperandIf(ConstantKind == ConstantKind.InvokeDynamic));

    #endregion

    #region Local variables

    /// <summary>
    /// Gets whether the instruction pushes the value of a local variable.
    /// </summary>
    public bool LoadsLocal => OpCode is >= OpCode.Iload and <= OpCode.Aload;

    /// <summary>
    /// Gets whether the instruction pops a value into a local variable.
    /// </summary>
    public bool StoresLocal => OpCode is >= OpCode.Istore and <= OpCode.Astore;

    /// <summary>
    /// Gets whether the instruction loads, stores or increments a local variable.
    /// </summary>
    public bool AccessesLocal => LoadsLocal || StoresLocal || OpCode == OpCode.Iinc;

    /// <summary>
    /// Gets the index of the local variable that the instruction uses.
    /// </summary>
    public int LocalIndex
    {
        get
        {
            AssertOperand(AccessesLocal || OpCode == OpCode.Ret);
            return _operand;
        }
    }

    /// <summary>
    /// Gets what iinc adds to the local variable.
    /// </summary>
    public int Increment => (int)GetSecondOperandIf(OpCode == OpCode.Iinc);

    #endregion

    #region Control flow

    /// <summary>
    /// Gets whether the instruction is a branch that is only taken if a condition holds.
    /// </summary>
    public bool IsConditionalBranch => OpCode is >= OpCode.Ifeq and <= OpCode.IfAcmpne or OpCode.IfNull or OpCode.IfNonNull;

    /// <summary>
    /// Gets whether the instruction is a branch with a single target, conditional or not.
    /// </summary>
    public bool IsBranch => IsConditionalBranch || OpCode is OpCode.Goto or OpCode.Jsr;

    /// <summary>
    /// Gets whether the instruction is a switch.
    /// </summary>
    public bool IsSwitch => OpCode == OpCode.LookupSwitch;

    /// <summary>
    /// Gets whether the instruction returns from the method.
    /// </summary>
    public bool IsReturn => OpCode is >= OpCode.Ireturn and <= OpCode.Return;

    /// <summary>
    /// Gets the index of the instruction that a branch leads to.
    /// </summary>
    public int BranchTarget
    {
        get
        {
            AssertOperand(IsBranch);
            return _operand;
        }
    }

    /// <summary>
    /// Gets the index of the instruction that the subroutine called by jsr returns to, or 0 if it doesn't return.
    /// </summary>
    public int SubroutineReturnTarget => (int)GetSecondOperandIf(OpCode == OpCode.Jsr);

    /// <summary>
    /// Gets the index of the default target of a switch among all switch targets of the method.
    /// </summary>
    public int FirstSwitchTargetIndex => GetOperandIf(IsSwitch);

    /// <summary>
    /// Gets the number of cases of a switch, without the default.
    /// </summary>
    public int SwitchCaseCount => (int)GetSecondOperandIf(IsSwitch);

    #endregion

    #region Fields, methods and arrays

    /// <summary>
    /// Gets whether the instruction reads or writes a field.
    /// </summary>
    public bool AccessesField => OpCode is >= OpCode.GetStatic and <= OpCode.PutField;

    /// <summary>
    /// Gets whether the instruction writes a field.
    /// </summary>
    public bool StoresField => OpCode is OpCode.PutStatic or OpCode.PutField;

    /// <summary>
    /// Gets whether the instruction loads or stores a component of an array, or gets its length.
    /// </summary>
    public bool AccessesArray => OpCode is >= OpCode.Iaload and <= OpCode.Saload or >= OpCode.Iastore and <= OpCode.Sastore or OpCode.Arraylength;

    /// <summary>
    /// Gets whether the instruction invokes a method or a dynamic call site.
    /// </summary>
    public bool InvokesMethod => OpCode is >= OpCode.InvokeVirtual and <= OpCode.InvokeDynamic;

    /// <summary>
    /// Gets the count operand of invokeinterface: the size of the arguments and of the object.
    /// </summary>
    public int InterfaceArgumentSize => (int)GetSecondOperandIf(OpCode == OpCode.InvokeInterface);

    /// <summary>
    /// Gets the number of dimensions whose lengths multianewarray pops.
    /// </summary>
    public int DimensionCount => (int)GetSecondOperandIf(OpCode == OpCode.Multianewarray);

    /// <summary>
    /// Gets the type of the components of the array that newarray creates.
    /// </summary>
    public ArrayComponentKind ComponentKind => (ArrayComponentKind)GetOperandIf(OpCode == OpCode.Newarray);

    #endregion

    /// <summary>
    /// Gets the first operand, after asserting that it has the meaning that the caller expects.
    /// </summary>
    /// <param name="hasMeaning"></param>
    /// <returns></returns>
    int GetOperandIf(bool hasMeaning)
    {
        AssertOperand(hasMeaning);
        return _operand;
    }

    /// <summary>
    /// Gets the second operand, after asserting that it has the meaning that the caller expects.
    /// </summary>
    /// <param name="hasMeaning"></param>
    /// <returns></returns>
    long GetSecondOperandIf(bool hasMeaning)
    {
        AssertOperand(hasMeaning);
        return _secondOperand;
    }

    /// <summary>
    /// Asserts that an operand has the meaning that the caller expects.
    /// </summary>
    /// <remarks>
    /// In a release build not even the argument is computed. So the operands that are read most often don't go through <see cref="GetOperandIf"/>.
    /// </remarks>
    /// <param name="hasMeaning"></param>
    [Conditional("DEBUG")]
    void AssertOperand(bool hasMeaning) => Debug.Assert(hasMeaning, $"{OpCode} doesn't have this operand");

    /// <inheritdoc />
    public override string ToString() => IsEndOfCode ? $"{Offset}: end of code" : $"{Offset}: {OpCode} {_operand} {_secondOperand}";

}
