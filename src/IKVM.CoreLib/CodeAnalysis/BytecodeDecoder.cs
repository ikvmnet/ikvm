using System;
using System.Buffers;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Decodes the Code attribute of a method, and checks the static constraints that the JVM specification puts on each instruction
/// (JVMS 4.9.1). They also apply to instructions that can never be executed.
/// </summary>
/// <remarks>
/// One object decodes one method of the class after the other.
/// </remarks>
sealed class BytecodeDecoder : IDisposable
{

    /// <summary>
    /// The highest number of dimensions that an array can have (JVMS 4.3.2).
    /// </summary>
    const int MaxDimensions = 255;

    readonly IJvmConstantPool _constantPool;
    readonly JvmCode _code = new();
    readonly Func<int, int> _getBranchTarget;

    /// <summary>
    /// The code in which every call of a subroutine has its own copy, if a method had some.
    /// </summary>
    JvmCode? _inlinedCode;

    /// <summary>
    /// The method that is being decoded.
    /// </summary>
    JvmMethod _method = null!;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="constantPool">The constant pool of the class that the methods belong to.</param>
    public BytecodeDecoder(IJvmConstantPool constantPool)
    {
        _constantPool = constantPool;
        _getBranchTarget = GetBranchTarget;
    }

    /// <summary>
    /// Decodes the code of a method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns>The code, which is only valid until the next method is decoded.</returns>
    /// <exception cref="BytecodeVerificationException"></exception>
    /// <exception cref="MalformedAttributeException">The exception table names an offset at which no instruction begins, or an empty
    /// range.</exception>
    public JvmCode Decode(JvmMethod method)
    {
        _method = method;
        _code.Clear();
        DecodeInstructions();
        _code.MapBranchTargets(_getBranchTarget);
        _code.ExceptionTable = DecodeExceptionTable();

        var code = _code;
        if (_code.HasSubroutines)
        {
            code = _inlinedCode ??= new();
            new SubroutineInliner(_code, code).Inline();
        }

        code.CountIncomingBranches();
        return code;
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _code.Dispose();
        _inlinedCode?.Dispose();
    }

    /// <summary>
    /// Decodes all instructions. Branches keep bytecode offsets as their targets until all instructions are known.
    /// </summary>
    void DecodeInstructions()
    {
        var bytes = _method.CodeAttribute.Code;
        var nextOffset = 0;

        try
        {
            foreach (var instruction in new CodeDecoder(bytes))
            {
                nextOffset = instruction.Offset + (int)instruction.Data.Length;
                DecodeInstruction(instruction);
            }
        }
        catch (InvalidCodeException e)
        {
            // the message of the decoder doesn't name an opcode that doesn't exist
            var opCode = (OpCode)bytes.Slice(nextOffset).First.Span[0];
            throw new BytecodeVerificationException(nextOffset, opCode.IsValid() ? e.Message : $"Bad instruction: {(byte)opCode:x2}");
        }

        // the decoder stops at a wide prefix without an instruction, but doesn't report it
        if (nextOffset < bytes.Length)
            throw new BytecodeVerificationException(nextOffset, "The code ends in the middle of an instruction");

        _code.Add(JvmInstruction.CreateEndOfCode(nextOffset));
    }

    /// <summary>
    /// Decodes an instruction and brings it into the canonical form.
    /// </summary>
    /// <param name="instruction"></param>
    void DecodeInstruction(in Instruction instruction)
    {
        int offset = instruction.Offset;
        var opCode = instruction.OpCode;
        switch (opCode)
        {
            case >= OpCode.IconstM1 and <= OpCode.Iconst5:
                _code.Add(JvmInstruction.CreateInt32Constant(offset, (int)opCode - (int)OpCode.Iconst0));
                break;
            case OpCode.Lconst0 or OpCode.Lconst1:
                _code.Add(JvmInstruction.CreateInt64Constant(offset, (int)opCode - (int)OpCode.Lconst0));
                break;
            case >= OpCode.Fconst0 and <= OpCode.Fconst2:
                _code.Add(JvmInstruction.CreateSingleConstant(offset, BitConverter.ToInt32(BitConverter.GetBytes((float)((int)opCode - (int)OpCode.Fconst0)), 0)));
                break;
            case OpCode.Dconst0 or OpCode.Dconst1:
                _code.Add(JvmInstruction.CreateDoubleConstant(offset, BitConverter.DoubleToInt64Bits((int)opCode - (int)OpCode.Dconst0)));
                break;
            case OpCode.Bipush:
                _code.Add(JvmInstruction.CreateInt32Constant(offset, instruction.AsBipush().Value));
                break;
            case OpCode.Sipush:
                _code.Add(JvmInstruction.CreateInt32Constant(offset, instruction.AsSipush().Value));
                break;
            case OpCode.Ldc:
                AddConstant(offset, instruction.AsLdc().Constant.Slot, isCategory2: false);
                break;
            case OpCode.LdcW:
                AddConstant(offset, instruction.AsLdcW().Constant.Slot, isCategory2: false);
                break;
            case OpCode.Ldc2W:
                AddConstant(offset, instruction.AsLdc2W().Constant.Slot, isCategory2: true);
                break;

            case >= OpCode.Iload and <= OpCode.Aload or >= OpCode.Istore and <= OpCode.Astore:
                AddLocalAccess(opCode, offset, GetLocalIndex(instruction));
                break;
            case >= OpCode.Iload0 and <= OpCode.Aload3:
                AddLocalAccessInOpCode(OpCode.Iload, offset, (int)opCode - (int)OpCode.Iload0);
                break;
            case >= OpCode.Istore0 and <= OpCode.Astore3:
                AddLocalAccessInOpCode(OpCode.Istore, offset, (int)opCode - (int)OpCode.Istore0);
                break;
            case OpCode.Iinc:
                var iinc = instruction.AsIinc();
                CheckLocalIndex(offset, iinc.Local);
                _code.Add(JvmInstruction.CreateIncrement(offset, iinc.Local, iinc.Value));
                break;

            case >= OpCode.Ifeq and <= OpCode.Goto or OpCode.IfNull or OpCode.IfNonNull or OpCode.GotoW:
                _code.Add(JvmInstruction.CreateBranch(opCode == OpCode.GotoW ? OpCode.Goto : opCode, offset, offset + GetBranchDistance(instruction)));
                break;
            case OpCode.Jsr or OpCode.JsrW:
                NoteSubroutine(offset);
                _code.Add(JvmInstruction.CreateBranch(OpCode.Jsr, offset, offset + GetBranchDistance(instruction)));
                break;
            case OpCode.Ret:
                NoteSubroutine(offset);
                AddLocalAccess(opCode, offset, instruction.AsRet().Local);
                break;
            case OpCode.TableSwitch:
                CheckSwitchPadding(instruction);
                AddSwitch(offset, instruction.AsTableSwitch());
                break;
            case OpCode.LookupSwitch:
                CheckSwitchPadding(instruction);
                AddSwitch(offset, instruction.AsLookupSwitch());
                break;

            case >= OpCode.GetStatic and <= OpCode.InvokeStatic or OpCode.New or OpCode.Anewarray or OpCode.Checkcast or OpCode.InstanceOf:
                AddSymbolicReference(opCode, offset, GetConstantIndex(instruction));
                break;
            case OpCode.InvokeInterface:
                var invokeInterface = instruction.AsInvokeInterface();
                if (invokeInterface.Zero != 0)
                    throw new BytecodeVerificationException(offset, "Fourth operand byte of invokeinterface must be zero");

                AddSymbolicReference(opCode, offset, invokeInterface.Method.Slot, invokeInterface.Count);
                break;
            case OpCode.InvokeDynamic:
                var invokeDynamic = instruction.AsInvokeDynamic();
                if (invokeDynamic.Zero != 0 || invokeDynamic.Zero2 != 0)
                    throw new BytecodeVerificationException(offset, "Third and fourth operand bytes of invokedynamic must be zero");

                AddSymbolicReference(opCode, offset, invokeDynamic.Method.Slot);
                break;
            case OpCode.Multianewarray:
                var multianewarray = instruction.AsMultianewarray();
                AddSymbolicReference(opCode, offset, multianewarray.Type.Slot, multianewarray.Dimensions);
                break;
            case OpCode.Newarray:
                var componentKind = (ArrayComponentKind)instruction.AsNewarray().Value;
                if (componentKind is < ArrayComponentKind.Boolean or > ArrayComponentKind.Long)
                    throw new BytecodeVerificationException(offset, $"Illegal newarray instruction, unknown type {(byte)componentKind}");

                _code.Add(JvmInstruction.CreateNewArray(offset, componentKind));
                break;

            default:
                _code.Add(JvmInstruction.Create(opCode, offset));
                break;
        }
    }

    #region Constants

    /// <summary>
    /// Adds an instruction that pushes a constant.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="constantIndex"></param>
    /// <param name="isCategory2">Whether the instruction is ldc2_w, which pushes values of type long and double. The others push all other values.</param>
    void AddConstant(int offset, int constantIndex, bool isCategory2)
    {
        var kind = _constantPool.GetKind(constantIndex);
        switch (kind)
        {
            case ConstantKind.Integer when !isCategory2:
                _code.Add(JvmInstruction.CreateInt32Constant(offset, _constantPool.GetInt32Bits(constantIndex)));
                break;
            case ConstantKind.Float when !isCategory2:
                _code.Add(JvmInstruction.CreateSingleConstant(offset, _constantPool.GetInt32Bits(constantIndex)));
                break;
            case ConstantKind.Long when isCategory2:
                _code.Add(JvmInstruction.CreateInt64Constant(offset, _constantPool.GetInt64Bits(constantIndex)));
                break;
            case ConstantKind.Double when isCategory2:
                _code.Add(JvmInstruction.CreateDoubleConstant(offset, _constantPool.GetInt64Bits(constantIndex)));
                break;

            case ConstantKind.String when !isCategory2:
            case ConstantKind.Class when !isCategory2 && _method.ClassFileVersion >= ClassFormatVersion.Java5:
            case ConstantKind.MethodType or ConstantKind.MethodHandle when !isCategory2 && _method.ClassFileVersion >= ClassFormatVersion.Java7:
                _code.Add(JvmInstruction.CreateResolvedConstant(offset, kind, constantIndex));
                break;

            default:
                throw CreateIllegalConstantException(offset, constantIndex);
        }
    }

    /// <summary>
    /// Adds an instruction that refers to a class, a field, a method or a call site.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="offset"></param>
    /// <param name="constantIndex"></param>
    /// <param name="secondOperand"></param>
    void AddSymbolicReference(OpCode opCode, int offset, int constantIndex, int secondOperand = 0)
    {
        if (!CanReferTo(opCode, _constantPool.GetKind(constantIndex)))
            throw CreateIllegalConstantException(offset, constantIndex);

        var name = _constantPool.GetName(constantIndex);
        switch (opCode)
        {
            case OpCode.New when name.StartsWith("[", StringComparison.Ordinal):
                throw new BytecodeVerificationException(offset, "Illegal new instruction, the class is an array class");
            case OpCode.Anewarray when GetDimensionCount(name) >= MaxDimensions:
                throw new BytecodeVerificationException(offset, $"Illegal anewarray instruction, array has more than {MaxDimensions} dimensions");
            case OpCode.Multianewarray when secondOperand == 0 || GetDimensionCount(name) < secondOperand:
                throw new BytecodeVerificationException(offset, $"Illegal dimension in multianewarray instruction: {secondOperand}");

            // only invokespecial can invoke a constructor, and no instruction can invoke a class initializer
            case >= OpCode.InvokeVirtual and <= OpCode.InvokeDynamic when name.StartsWith("<", StringComparison.Ordinal) && !(opCode == OpCode.InvokeSpecial && name == StringConstants.INIT):
                throw new BytecodeVerificationException(offset, $"Illegal call to internal method {name}");
        }

        _code.Add(JvmInstruction.CreateSymbolicReference(opCode, offset, constantIndex, secondOperand));
    }

    /// <summary>
    /// Gets whether an instruction can refer to a kind of constant.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="kind"></param>
    /// <returns></returns>
    bool CanReferTo(OpCode opCode, ConstantKind kind) => opCode switch
    {
        >= OpCode.GetStatic and <= OpCode.PutField => kind == ConstantKind.Fieldref,
        OpCode.InvokeVirtual => kind == ConstantKind.Methodref,

        // since Java 8, interfaces can have methods that these two invoke
        OpCode.InvokeSpecial or OpCode.InvokeStatic => kind == ConstantKind.Methodref || kind == ConstantKind.InterfaceMethodref && _method.ClassFileVersion >= ClassFormatVersion.Java8,

        OpCode.InvokeInterface => kind == ConstantKind.InterfaceMethodref,
        OpCode.InvokeDynamic => kind == ConstantKind.InvokeDynamic,
        _ => kind == ConstantKind.Class,
    };

    /// <summary>
    /// Gets the number of dimensions of an array class, or 0 for any other class.
    /// </summary>
    /// <param name="className"></param>
    /// <returns></returns>
    static int GetDimensionCount(string className) => className.Length - className.AsSpan().TrimStart('[').Length;

    /// <summary>
    /// Creates the exception for an instruction that refers to a constant of the wrong kind.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    static BytecodeVerificationException CreateIllegalConstantException(int offset, int constantIndex) => new(offset, $"Illegal type at constant pool entry {constantIndex}");

    #endregion

    #region Local variables

    /// <summary>
    /// Adds an instruction that loads or stores a local variable, or ret.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="offset"></param>
    /// <param name="localIndex"></param>
    void AddLocalAccess(OpCode opCode, int offset, int localIndex)
    {
        // values of type long and double take two local variables
        var isCategory2 = opCode is OpCode.Lload or OpCode.Dload or OpCode.Lstore or OpCode.Dstore;
        CheckLocalIndex(offset, isCategory2 ? localIndex + 1 : localIndex);

        _code.Add(JvmInstruction.CreateLocalAccess(opCode, offset, localIndex));
        if (localIndex == 0 && opCode is >= OpCode.Istore and <= OpCode.Astore)
            _code.StoresIntoLocal0 = true;
    }

    /// <summary>
    /// Adds an instruction whose opcode contains the index of the local variable, such as iload_1. There are four of them for each type.
    /// </summary>
    /// <param name="first">The general form for the type int. Those for the other types follow it.</param>
    /// <param name="offset"></param>
    /// <param name="number">The number of the opcode among those with a local variable.</param>
    void AddLocalAccessInOpCode(OpCode first, int offset, int number) => AddLocalAccess((OpCode)((int)first + number / 4), offset, number % 4);

    /// <summary>
    /// Throws if the method doesn't have a local variable.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="localIndex"></param>
    void CheckLocalIndex(int offset, int localIndex)
    {
        if (localIndex >= _method.CodeAttribute.MaxLocals)
            throw new BytecodeVerificationException(offset, $"Illegal local variable number {localIndex}");
    }

    /// <summary>
    /// Gets the index of the local variable that an instruction loads or stores.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    static int GetLocalIndex(in Instruction instruction) => instruction.OpCode switch
    {
        OpCode.Iload => instruction.AsIload().Local,
        OpCode.Lload => instruction.AsLload().Local,
        OpCode.Fload => instruction.AsFload().Local,
        OpCode.Dload => instruction.AsDload().Local,
        OpCode.Aload => instruction.AsAload().Local,
        OpCode.Istore => instruction.AsIstore().Local,
        OpCode.Lstore => instruction.AsLstore().Local,
        OpCode.Fstore => instruction.AsFstore().Local,
        OpCode.Dstore => instruction.AsDstore().Local,
        _ => instruction.AsAstore().Local,
    };

    #endregion

    #region Control flow

    /// <summary>
    /// Notes that the method contains jsr or ret, and throws if the version of the class file doesn't allow them any more.
    /// </summary>
    /// <param name="offset"></param>
    void NoteSubroutine(int offset)
    {
        if (_method.ClassFileVersion >= ClassFormatVersion.Java7)
            throw new BytecodeVerificationException(offset, "jsr and ret are not supported by this class file version");

        _code.HasSubroutines = true;
    }

    /// <summary>
    /// Adds a switch whose keys are consecutive.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="instruction"></param>
    void AddSwitch(int offset, in TableSwitchInstruction instruction)
    {
        var first = _code.AddSwitchTarget(0, offset + instruction.DefaultTarget);
        for (var i = 0; i < instruction.Cases.Count; i++)
            _code.AddSwitchTarget(instruction.Low + i, offset + instruction.Cases[i]);

        _code.Add(JvmInstruction.CreateSwitch(offset, first, instruction.Cases.Count));
    }

    /// <summary>
    /// Adds a switch with arbitrary keys, which have to be sorted.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="instruction"></param>
    void AddSwitch(int offset, in LookupSwitchInstruction instruction)
    {
        var first = _code.AddSwitchTarget(0, offset + instruction.DefaultTarget);
        for (var i = 0; i < instruction.Cases.Count; i++)
        {
            if (i > 0 && instruction.Cases[i].Key <= instruction.Cases[i - 1].Key)
                throw new BytecodeVerificationException(offset, "Bad lookupswitch instruction, the keys are not sorted");

            _code.AddSwitchTarget(instruction.Cases[i].Key, offset + instruction.Cases[i].Target);
        }

        _code.Add(JvmInstruction.CreateSwitch(offset, first, instruction.Cases.Count));
    }

    /// <summary>
    /// Throws if the bytes that align the operands of a switch aren't 0. Only class files before Java 7 have this constraint.
    /// </summary>
    /// <param name="instruction"></param>
    void CheckSwitchPadding(in Instruction instruction)
    {
        if (_method.ClassFileVersion >= ClassFormatVersion.Java7)
            return;

        // the operands start at the next offset that is a multiple of 4
        foreach (var padding in instruction.Data.Slice(1, 3 - instruction.Offset % 4).ToArray())
            if (padding != 0)
                throw new BytecodeVerificationException(instruction.Offset, "Nonzero padding byte in lookupswitch or tableswitch");
    }

    /// <summary>
    /// Gets how far a branch goes, in bytes.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    static int GetBranchDistance(in Instruction instruction) => instruction.OpCode switch
    {
        OpCode.Ifeq => instruction.AsIfeq().Target,
        OpCode.Ifne => instruction.AsIfne().Target,
        OpCode.Iflt => instruction.AsIflt().Target,
        OpCode.Ifge => instruction.AsIfge().Target,
        OpCode.Ifgt => instruction.AsIfgt().Target,
        OpCode.Ifle => instruction.AsIfle().Target,
        OpCode.IfIcmpeq => instruction.AsIfIcmpeq().Target,
        OpCode.IfIcmpne => instruction.AsIfIcmpne().Target,
        OpCode.IfIcmplt => instruction.AsIfIcmplt().Target,
        OpCode.IfIcmpge => instruction.AsIfIcmpge().Target,
        OpCode.IfIcmpgt => instruction.AsIfIcmpgt().Target,
        OpCode.IfIcmple => instruction.AsIfIcmple().Target,
        OpCode.IfAcmpeq => instruction.AsIfAcmpeq().Target,
        OpCode.IfAcmpne => instruction.AsIfAcmpne().Target,
        OpCode.IfNull => instruction.AsIfNull().Target,
        OpCode.IfNonNull => instruction.AsIfNonNull().Target,
        OpCode.Goto => instruction.AsGoto().Target,
        OpCode.GotoW => instruction.AsGotoW().Target,
        OpCode.Jsr => instruction.AsJsr().Target,
        _ => instruction.AsJsrW().Target,
    };

    /// <summary>
    /// Gets the index of the instruction that a branch to a bytecode offset leads to.
    /// </summary>
    /// <param name="offset"></param>
    /// <returns></returns>
    int GetBranchTarget(int offset)
    {
        var index = _code.FindInstruction(offset);
        if (index < 0)
            throw new BytecodeVerificationException(offset, "Illegal target of jump or branch");

        return index;
    }

    /// <summary>
    /// Decodes the exception table.
    /// </summary>
    /// <returns></returns>
    JvmExceptionTableEntry[] DecodeExceptionTable()
    {
        var table = _method.CodeAttribute.ExceptionTable;
        if (table.Count == 0)
            return [];

        var entries = new JvmExceptionTableEntry[table.Count];
        for (var i = 0; i < entries.Length; i++)
            entries[i] = DecodeExceptionTableEntry(table[i]);

        return entries;
    }

    /// <summary>
    /// Decodes an entry of the exception table.
    /// </summary>
    /// <param name="entry"></param>
    /// <returns></returns>
    JvmExceptionTableEntry DecodeExceptionTableEntry(in ExceptionHandler entry)
    {
        var start = _code.FindInstruction(entry.StartOffset);
        if (start < 0)
            throw new MalformedAttributeException(entry.StartOffset, $"Illegal exception table start_pc {entry.StartOffset}");

        // an entry may extend up to the end of the code
        var end = entry.EndOffset == _method.CodeAttribute.Code.Length ? _code.Count : _code.FindInstruction(entry.EndOffset);
        if (end < 0)
            throw new MalformedAttributeException(entry.EndOffset, $"Illegal exception table end_pc {entry.EndOffset}");

        if (start >= end)
            throw new MalformedAttributeException(entry.StartOffset, "Invalid exception table range");

        var handler = _code.FindInstruction(entry.HandlerOffset);
        if (handler < 0)
            throw new MalformedAttributeException(entry.HandlerOffset, $"Illegal exception table handler_pc {entry.HandlerOffset}");

        return new(start, end, handler, entry.CatchType.Slot);
    }

    #endregion

    /// <summary>
    /// Gets the index of the constant that an instruction refers to, or 0 if it doesn't refer to any.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    public static int GetConstantIndex(in Instruction instruction) => instruction.OpCode switch
    {
        OpCode.Ldc => instruction.AsLdc().Constant.Slot,
        OpCode.LdcW => instruction.AsLdcW().Constant.Slot,
        OpCode.Ldc2W => instruction.AsLdc2W().Constant.Slot,
        OpCode.GetStatic => instruction.AsGetStatic().Field.Slot,
        OpCode.PutStatic => instruction.AsPutStatic().Field.Slot,
        OpCode.GetField => instruction.AsGetField().Field.Slot,
        OpCode.PutField => instruction.AsPutField().Field.Slot,
        OpCode.InvokeVirtual => instruction.AsInvokeVirtual().Method.Slot,
        OpCode.InvokeSpecial => instruction.AsInvokeSpecial().Method.Slot,
        OpCode.InvokeStatic => instruction.AsInvokeStatic().Method.Slot,
        OpCode.InvokeInterface => instruction.AsInvokeInterface().Method.Slot,
        OpCode.InvokeDynamic => instruction.AsInvokeDynamic().Method.Slot,
        OpCode.New => instruction.AsNew().Constant.Slot,
        OpCode.Anewarray => instruction.AsAnewarray().Constant.Slot,
        OpCode.Checkcast => instruction.AsCheckcast().Type.Slot,
        OpCode.InstanceOf => instruction.AsInstanceOf().Type.Slot,
        OpCode.Multianewarray => instruction.AsMultianewarray().Type.Slot,
        _ => 0,
    };

}
