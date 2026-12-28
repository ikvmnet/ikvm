using System;
using System.Buffers.Binary;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Goes through the code of a method as it is in the class file, from one instruction to the next (JVMS 4.7.3).
/// </summary>
/// <remarks>
/// <para>
/// When the reader comes to an instruction, it checks that there is such an instruction and that all of its bytes are there. After that the
/// operands can be read without another check. It doesn't check what the operands say.
/// </para>
/// <para>
/// IKVM.ByteCode can read instructions, too. It checks the opcode again for each operand, and also reads code that isn't in one piece. That takes too
/// long for the compiler, which reads every instruction of every method.
/// </para>
/// </remarks>
ref struct InstructionReader
{

    readonly ReadOnlySpan<byte> _code;
    int _offset;
    int _nextOffset;
    OpCode _opCode;
    bool _isWide;

    /// <summary>
    /// Initializes a new instance. The reader stands before the first instruction.
    /// </summary>
    /// <param name="code"></param>
    public InstructionReader(ReadOnlySpan<byte> code)
    {
        _code = code;
        _offset = 0;
        _nextOffset = 0;
        _opCode = OpCode.Nop;
        _isWide = false;
    }

    /// <summary>
    /// Goes on to the next instruction. Returns <c>false</c> at the end of the code.
    /// </summary>
    /// <returns></returns>
    /// <exception cref="BytecodeVerificationException">There is no such instruction, or the code ends in the middle of it.</exception>
    public bool Read()
    {
        _offset = _nextOffset;
        if (_offset == _code.Length)
            return false;

        _opCode = (OpCode)_code[_offset];
        _isWide = false;
        int size = s_sizes[(int)_opCode];
        if (size == 0)
            size = GetVariableSize();

        RequireBytes(size);
        _nextOffset = _offset + size;
        return true;
    }

    /// <summary>
    /// Gets the offset of the instruction in the code. At the end of the code it is the length of the code.
    /// </summary>
    public readonly BytecodeOffset Offset => new(_offset);

    /// <summary>
    /// Gets the opcode. For an instruction with the prefix wide it is the opcode after that.
    /// </summary>
    public readonly OpCode OpCode => _opCode;

    #region Operands

    /// <summary>
    /// Gets the number that bipush or sipush pushes.
    /// </summary>
    public readonly int Immediate => _opCode == OpCode.Bipush ? (sbyte)ReadByte(1) : ReadInt16(1);

    /// <summary>
    /// Gets the index of the local variable that the instruction uses.
    /// </summary>
    public readonly int LocalIndex => _isWide ? ReadUInt16(2) : ReadByte(1);

    /// <summary>
    /// Gets what iinc adds to the local variable.
    /// </summary>
    public readonly int Increment => _isWide ? ReadInt16(4) : (sbyte)ReadByte(2);

    /// <summary>
    /// Gets whether the instruction refers to a constant.
    /// </summary>
    public readonly bool HasConstant => _opCode is >= OpCode.Ldc and <= OpCode.Ldc2W or >= OpCode.GetStatic and <= OpCode.New or OpCode.Anewarray or OpCode.Checkcast or OpCode.InstanceOf or OpCode.Multianewarray;

    /// <summary>
    /// Gets the index of the constant that the instruction refers to.
    /// </summary>
    public readonly int ConstantIndex => _opCode == OpCode.Ldc ? ReadByte(1) : ReadUInt16(1);

    /// <summary>
    /// Gets the count operand of invokeinterface: the size of the arguments and of the object.
    /// </summary>
    public readonly int InterfaceArgumentSize => ReadByte(3);

    /// <summary>
    /// Gets the number of dimensions whose lengths multianewarray pops.
    /// </summary>
    public readonly int DimensionCount => ReadByte(3);

    /// <summary>
    /// Gets the type of the components of the array that newarray creates. This can also be a number that isn't in the enum.
    /// </summary>
    public readonly ArrayComponentKind ComponentKind => (ArrayComponentKind)ReadByte(1);

    /// <summary>
    /// Gets the offset of the instruction that a branch leads to.
    /// </summary>
    public readonly BytecodeOffset BranchTarget => new(_offset + (_opCode is OpCode.GotoW or OpCode.JsrW ? ReadInt32(1) : ReadInt16(1)));

    /// <summary>
    /// Gets whether the bytes are 0 that only fill the instruction: those before the operands of a switch, and the last ones of invokeinterface and
    /// invokedynamic.
    /// </summary>
    public readonly bool HasZeroPadding => _opCode switch
    {
        OpCode.InvokeInterface => IsZero(position: 4, count: 1),
        OpCode.InvokeDynamic => IsZero(position: 3, count: 2),
        _ => IsZero(position: 1, count: SwitchPosition - 1),
    };

    #endregion

    #region Switches

    /// <summary>
    /// Gets the position in a switch at which its operands begin. Their offset in the code has to be a multiple of 4.
    /// </summary>
    readonly int SwitchPosition => 4 - _offset % 4;

    /// <summary>
    /// Gets the lowest key of tableswitch.
    /// </summary>
    readonly int LowestKey => ReadInt32(SwitchPosition + 4);

    /// <summary>
    /// Gets the highest key of tableswitch. It has a target for each key from the lowest to the highest.
    /// </summary>
    readonly int HighestKey => ReadInt32(SwitchPosition + 8);

    /// <summary>
    /// Gets the number of pairs of lookupswitch. Each consists of a key and a target.
    /// </summary>
    readonly int PairCount => ReadInt32(SwitchPosition + 4);

    /// <summary>
    /// Gets the position in a switch at which the cases begin: the targets of tableswitch, or the pairs of lookupswitch.
    /// </summary>
    readonly int CasesPosition => SwitchPosition + (_opCode == OpCode.TableSwitch ? 12 : 8);

    /// <summary>
    /// Gets the number of bytes that a case of a switch has.
    /// </summary>
    readonly int CaseSize => _opCode == OpCode.TableSwitch ? 4 : 8;

    /// <summary>
    /// Gets the offset of the instruction that a switch leads to if no case matches.
    /// </summary>
    public readonly BytecodeOffset DefaultTarget => new(_offset + ReadInt32(SwitchPosition));

    /// <summary>
    /// Gets the number of cases of a switch, without the default.
    /// </summary>
    public readonly int CaseCount => _opCode == OpCode.TableSwitch ? HighestKey - LowestKey + 1 : PairCount;

    /// <summary>
    /// Gets the key of a case of a switch, and the offset of the instruction that the case leads to.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public readonly (int Key, BytecodeOffset Target) GetCase(int index)
    {
        var position = CasesPosition + CaseSize * index;
        return _opCode == OpCode.TableSwitch
            ? (LowestKey + index, new(_offset + ReadInt32(position)))
            : (ReadInt32(position), new(_offset + ReadInt32(position + 4)));
    }

    #endregion

    #region Sizes

    /// <summary>
    /// The size of each instruction by its opcode, or 0 if the opcode doesn't determine it.
    /// </summary>
    static readonly byte[] s_sizes = CreateSizes();

    /// <summary>
    /// Creates the table of sizes.
    /// </summary>
    /// <returns></returns>
    static byte[] CreateSizes()
    {
        var sizes = new byte[byte.MaxValue + 1];
        for (var i = 0; i < sizes.Length; i++)
            sizes[i] = GetFixedSize((OpCode)i);

        return sizes;
    }

    /// <summary>
    /// Gets the number of bytes that an instruction has with its opcode, or 0 if the opcode doesn't determine it.
    /// </summary>
    /// <param name="opCode"></param>
    /// <returns></returns>
    static byte GetFixedSize(OpCode opCode) => opCode switch
    {
        // tableswitch, lookupswitch and wide depend on what follows, and the others are no instructions
        OpCode.TableSwitch or OpCode.LookupSwitch or OpCode.Wide or > OpCode.JsrW => 0,

        // a number
        OpCode.Bipush or OpCode.Newarray => 2,
        OpCode.Sipush => 3,

        // the index of a local variable, for iinc also a number
        >= OpCode.Iload and <= OpCode.Aload or >= OpCode.Istore and <= OpCode.Astore or OpCode.Ret => 2,
        OpCode.Iinc => 3,

        // the index of a constant, for the last three also one or two bytes more
        OpCode.Ldc => 2,
        OpCode.LdcW or OpCode.Ldc2W or >= OpCode.GetStatic and <= OpCode.InvokeStatic or OpCode.New or OpCode.Anewarray or OpCode.Checkcast or OpCode.InstanceOf => 3,
        OpCode.Multianewarray => 4,
        OpCode.InvokeInterface or OpCode.InvokeDynamic => 5,

        // how far a branch goes
        >= OpCode.Ifeq and <= OpCode.Jsr or OpCode.IfNull or OpCode.IfNonNull => 3,
        OpCode.GotoW or OpCode.JsrW => 5,

        // nothing
        _ => 1,
    };

    /// <summary>
    /// Gets the size of an instruction whose opcode doesn't determine it.
    /// </summary>
    /// <returns></returns>
    int GetVariableSize()
    {
        switch (_opCode)
        {
            case OpCode.Wide:
                return ReadWidePrefix();

            case OpCode.TableSwitch:
                RequireBytes(CasesPosition);
                if (LowestKey > HighestKey)
                    throw new BytecodeVerificationException(Offset, "low must be less than or equal to high in tableswitch");

                return GetSwitchSize((long)HighestKey - LowestKey + 1);

            case OpCode.LookupSwitch:
                RequireBytes(CasesPosition);
                if (PairCount < 0)
                    throw new BytecodeVerificationException(Offset, "number of keys in lookupswitch less than 0");

                return GetSwitchSize(PairCount);

            default:
                throw new BytecodeVerificationException(Offset, $"Bad instruction: {(byte)_opCode:x2}");
        }
    }

    /// <summary>
    /// Goes on to the opcode after the prefix wide, and gets the size of both together.
    /// </summary>
    /// <returns></returns>
    int ReadWidePrefix()
    {
        RequireBytes(2);
        _opCode = (OpCode)ReadByte(1);
        _isWide = true;
        return _opCode switch
        {
            >= OpCode.Iload and <= OpCode.Aload or >= OpCode.Istore and <= OpCode.Astore or OpCode.Ret => 4,
            OpCode.Iinc => 6,
            _ => throw new BytecodeVerificationException(Offset, "Bad wide instruction"),
        };
    }

    /// <summary>
    /// Gets the size of a switch.
    /// </summary>
    /// <param name="caseCount">The number of cases. It can be so large that the code can't contain them all.</param>
    /// <returns></returns>
    readonly int GetSwitchSize(long caseCount) => CasesPosition + CaseSize * (int)Math.Min(caseCount, _code.Length);

    /// <summary>
    /// Throws if the code ends before the instruction has a number of bytes.
    /// </summary>
    /// <param name="count"></param>
    readonly void RequireBytes(int count)
    {
        if (count > _code.Length - _offset)
            throw new BytecodeVerificationException(Offset, "The code ends in the middle of an instruction");
    }

    #endregion

    #region Bytes

    /// <summary>
    /// Reads an unsigned number of one byte.
    /// </summary>
    /// <param name="position">Its position in the instruction. The opcode has the position 0.</param>
    /// <returns></returns>
    readonly byte ReadByte(int position) => _code[_offset + position];

    /// <summary>
    /// Gets whether some bytes of the instruction are all 0.
    /// </summary>
    /// <param name="position"></param>
    /// <param name="count"></param>
    /// <returns></returns>
    readonly bool IsZero(int position, int count)
    {
        foreach (var value in _code.Slice(_offset + position, count))
            if (value != 0)
                return false;

        return true;
    }

    /// <summary>
    /// Reads an unsigned number of two bytes.
    /// </summary>
    /// <param name="position"></param>
    /// <returns></returns>
    readonly ushort ReadUInt16(int position) => BinaryPrimitives.ReadUInt16BigEndian(_code.Slice(_offset + position));

    /// <summary>
    /// Reads a signed number of two bytes.
    /// </summary>
    /// <param name="position"></param>
    /// <returns></returns>
    readonly short ReadInt16(int position) => (short)ReadUInt16(position);

    /// <summary>
    /// Reads a signed number of four bytes.
    /// </summary>
    /// <param name="position"></param>
    /// <returns></returns>
    readonly int ReadInt32(int position) => BinaryPrimitives.ReadInt32BigEndian(_code.Slice(_offset + position));

    #endregion

}
