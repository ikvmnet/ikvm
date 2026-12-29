using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Collections;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Decodes the Code attribute of a method, and checks the static constraints that the JVM specification puts on each instruction
/// (JVMS 4.9.1). They also apply to instructions that can never be executed.
/// </summary>
/// <remarks>
/// One object decodes one method of the class after the other.
/// </remarks>
/// <typeparam name="TContext">What answers the questions about the method and its constants.</typeparam>
/// <typeparam name="TJvmClassMethod">The representation of a method of the class.</typeparam>
sealed class BytecodeDecoder<TContext, TJvmClassMethod> : IDisposable
    where TContext : IBytecodeDecoderContext<TJvmClassMethod>
    where TJvmClassMethod : notnull
{

    /// <summary>
    /// The highest number of dimensions that an array can have (JVMS 4.3.2).
    /// </summary>
    const int MaxDimensions = 255;

    readonly TContext _context;
    readonly ClassFormatVersion _version;
    readonly JvmCodeBuilder _builder = new();

    /// <summary>
    /// Where each branch with a single target leads, and its index. Only when all instructions are known, the offsets can be turned into indexes.
    /// </summary>
    readonly ArrayBuilder<(int Index, BytecodeOffset Target)> _branches = new();

    /// <summary>
    /// Where the targets of all switches lead, in the order in which they are added.
    /// </summary>
    readonly ArrayBuilder<BytecodeOffset> _switchTargets = new();

    /// <summary>
    /// The method that is being decoded.
    /// </summary>
    TJvmClassMethod _method = default!;

    /// <summary>
    /// The number of local variables of the method.
    /// </summary>
    int _maxLocals;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="context"></param>
    public BytecodeDecoder(TContext context)
    {
        _context = context;
        _version = context.Version;
    }

    /// <summary>
    /// Decodes the code of a method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    /// <exception cref="BytecodeVerificationException"></exception>
    /// <exception cref="MalformedAttributeException">The exception table names an offset at which no instruction begins, or an empty
    /// range.</exception>
    public JvmCode Decode(TJvmClassMethod method)
    {
        _method = method;
        _maxLocals = _context.GetMaxLocals(method);
        _builder.Clear();
        _branches.Clear();
        _switchTargets.Clear();
        DecodeInstructions();
        ResolveBranchTargets();

        var code = _builder.ToCode(DecodeExceptionTable());
        return code.HasSubroutines ? Subroutines.Inline(code, _builder) : code;
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _builder.Dispose();
        _branches.Dispose();
        _switchTargets.Dispose();
    }

    /// <summary>
    /// Decodes all instructions. What the branches lead to follows in <see cref="ResolveBranchTargets"/>.
    /// </summary>
    void DecodeInstructions()
    {
        var reader = new InstructionReader(_context.GetCode(_method));
        while (reader.Read())
            DecodeInstruction(reader);

        _builder.Add(JvmInstruction.CreateEndOfCode(reader.Offset));
    }

    /// <summary>
    /// Decodes an instruction and brings it into the canonical form.
    /// </summary>
    /// <param name="instruction">A reader that stands at the instruction.</param>
    void DecodeInstruction(in InstructionReader instruction)
    {
        var offset = instruction.Offset;
        var opCode = instruction.OpCode;
        switch (opCode)
        {
            case >= OpCode.IconstM1 and <= OpCode.Iconst5:
                _builder.Add(JvmInstruction.CreateInt32Constant(offset, (int)opCode - (int)OpCode.Iconst0));
                break;
            case OpCode.Lconst0 or OpCode.Lconst1:
                _builder.Add(JvmInstruction.CreateInt64Constant(offset, (int)opCode - (int)OpCode.Lconst0));
                break;
            case >= OpCode.Fconst0 and <= OpCode.Fconst2:
                _builder.Add(JvmInstruction.CreateSingleConstant(offset, BitConverter.ToInt32(BitConverter.GetBytes((float)((int)opCode - (int)OpCode.Fconst0)), 0)));
                break;
            case OpCode.Dconst0 or OpCode.Dconst1:
                _builder.Add(JvmInstruction.CreateDoubleConstant(offset, BitConverter.DoubleToInt64Bits((int)opCode - (int)OpCode.Dconst0)));
                break;
            case OpCode.Bipush or OpCode.Sipush:
                _builder.Add(JvmInstruction.CreateInt32Constant(offset, instruction.Immediate));
                break;
            case OpCode.Ldc or OpCode.LdcW:
                AddConstant(offset, instruction.ConstantIndex, isCategory2: false);
                break;
            case OpCode.Ldc2W:
                AddConstant(offset, instruction.ConstantIndex, isCategory2: true);
                break;

            case >= OpCode.Iload and <= OpCode.Aload or >= OpCode.Istore and <= OpCode.Astore:
                AddLocalAccess(opCode, offset, instruction.LocalIndex);
                break;
            case >= OpCode.Iload0 and <= OpCode.Aload3:
                AddLocalAccessInOpCode(OpCode.Iload, offset, (int)opCode - (int)OpCode.Iload0);
                break;
            case >= OpCode.Istore0 and <= OpCode.Astore3:
                AddLocalAccessInOpCode(OpCode.Istore, offset, (int)opCode - (int)OpCode.Istore0);
                break;
            case OpCode.Iinc:
                CheckLocalIndex(offset, instruction.LocalIndex);
                _builder.Add(JvmInstruction.CreateIncrement(offset, instruction.LocalIndex, instruction.Increment));
                break;

            case >= OpCode.Ifeq and <= OpCode.Goto or OpCode.IfNull or OpCode.IfNonNull or OpCode.GotoW:
                AddBranch(opCode == OpCode.GotoW ? OpCode.Goto : opCode, offset, instruction.BranchTarget);
                break;
            case OpCode.Jsr or OpCode.JsrW:
                NoteSubroutine(offset);
                AddBranch(OpCode.Jsr, offset, instruction.BranchTarget);
                break;
            case OpCode.Ret:
                NoteSubroutine(offset);
                AddLocalAccess(opCode, offset, instruction.LocalIndex);
                break;
            case OpCode.TableSwitch or OpCode.LookupSwitch:
                AddSwitch(instruction);
                break;

            case >= OpCode.GetStatic and <= OpCode.InvokeStatic or OpCode.New or OpCode.Anewarray or OpCode.Checkcast or OpCode.InstanceOf:
                AddSymbolicReference(opCode, offset, instruction.ConstantIndex);
                break;
            case OpCode.InvokeInterface:
                if (!instruction.HasZeroPadding)
                    throw new BytecodeVerificationException(offset, "Fourth operand byte of invokeinterface must be zero");

                AddSymbolicReference(opCode, offset, instruction.ConstantIndex, secondOperand: instruction.InterfaceArgumentSize);
                break;
            case OpCode.InvokeDynamic:
                if (!instruction.HasZeroPadding)
                    throw new BytecodeVerificationException(offset, "Third and fourth operand bytes of invokedynamic must be zero");

                AddSymbolicReference(opCode, offset, instruction.ConstantIndex);
                break;
            case OpCode.Multianewarray:
                AddSymbolicReference(opCode, offset, instruction.ConstantIndex, secondOperand: instruction.DimensionCount);
                break;
            case OpCode.Newarray:
                var componentKind = instruction.ComponentKind;
                if (componentKind is < ArrayComponentKind.Boolean or > ArrayComponentKind.Long)
                    throw new BytecodeVerificationException(offset, $"Illegal newarray instruction, unknown type {(byte)componentKind}");

                _builder.Add(JvmInstruction.CreateNewArray(offset, componentKind));
                break;

            default:
                _builder.Add(JvmInstruction.Create(opCode, offset));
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
    void AddConstant(BytecodeOffset offset, int constantIndex, bool isCategory2)
    {
        var kind = _context.GetConstantKind(constantIndex);
        switch (kind)
        {
            case ConstantKind.Integer when !isCategory2:
                _builder.Add(JvmInstruction.CreateInt32Constant(offset, _context.GetInt32Bits(constantIndex)));
                break;
            case ConstantKind.Float when !isCategory2:
                _builder.Add(JvmInstruction.CreateSingleConstant(offset, _context.GetInt32Bits(constantIndex)));
                break;
            case ConstantKind.Long when isCategory2:
                _builder.Add(JvmInstruction.CreateInt64Constant(offset, _context.GetInt64Bits(constantIndex)));
                break;
            case ConstantKind.Double when isCategory2:
                _builder.Add(JvmInstruction.CreateDoubleConstant(offset, _context.GetInt64Bits(constantIndex)));
                break;

            case ConstantKind.String when !isCategory2:
            case ConstantKind.Class when !isCategory2 && _version >= ClassFormatVersion.Java5:
            case ConstantKind.MethodType or ConstantKind.MethodHandle when !isCategory2 && _version >= ClassFormatVersion.Java7:
                _builder.Add(JvmInstruction.CreateUnresolvedConstant(offset, kind, constantIndex));
                break;

            // since Java 11 a bootstrap method can compute a constant, which can also be a long or a double
            case ConstantKind.Dynamic when _version >= ClassFormatVersion.Java11 && (_context.GetConstantDescriptor(constantIndex) is "J" or "D") == isCategory2:
                _builder.Add(JvmInstruction.CreateUnresolvedConstant(offset, kind, constantIndex));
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
    void AddSymbolicReference(OpCode opCode, BytecodeOffset offset, int constantIndex, int secondOperand = 0)
    {
        if (!CanReferTo(opCode, _context.GetConstantKind(constantIndex)))
            throw CreateIllegalConstantException(offset, constantIndex);

        if (FindNameError(opCode, constantIndex, secondOperand) is { } error)
            throw new BytecodeVerificationException(offset, error);

        _builder.Add(JvmInstruction.CreateSymbolicReference(opCode, offset, constantIndex, secondOperand));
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
        OpCode.InvokeSpecial or OpCode.InvokeStatic => kind == ConstantKind.Methodref || kind == ConstantKind.InterfaceMethodref && _version >= ClassFormatVersion.Java8,

        OpCode.InvokeInterface => kind == ConstantKind.InterfaceMethodref,
        OpCode.InvokeDynamic => kind == ConstantKind.InvokeDynamic,
        _ => kind == ConstantKind.Class,
    };

    /// <summary>
    /// Finds out whether an instruction can refer to a class or a method with that name. Gets what is wrong, or null.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="constantIndex"></param>
    /// <param name="dimensionCount">The number of dimensions for multianewarray.</param>
    /// <returns></returns>
    string? FindNameError(OpCode opCode, int constantIndex, int dimensionCount) => opCode switch
    {
        OpCode.New when GetDimensionCount(constantIndex) > 0 => "Illegal new instruction, the class is an array class",
        OpCode.Anewarray when GetDimensionCount(constantIndex) >= MaxDimensions => $"Illegal anewarray instruction, array has more than {MaxDimensions} dimensions",
        OpCode.Multianewarray when dimensionCount == 0 || GetDimensionCount(constantIndex) < dimensionCount => $"Illegal dimension in multianewarray instruction: {dimensionCount}",

        // only invokespecial can invoke a constructor, and no instruction can invoke a class initializer
        >= OpCode.InvokeVirtual and <= OpCode.InvokeDynamic when _context.GetConstantName(constantIndex) is ['<', ..] name && !(opCode == OpCode.InvokeSpecial && name == StringConstants.INIT) => $"Illegal call to internal method {name}",
        _ => null,
    };

    /// <summary>
    /// Gets the number of dimensions of an array class, or 0 for any other class.
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    int GetDimensionCount(int constantIndex)
    {
        var name = _context.GetConstantName(constantIndex);
        return name.Length - name.AsSpan().TrimStart('[').Length;
    }

    /// <summary>
    /// Creates the exception for an instruction that refers to a constant of the wrong kind.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    static BytecodeVerificationException CreateIllegalConstantException(BytecodeOffset offset, int constantIndex) => new(offset, $"Illegal type at constant pool entry {constantIndex}");

    #endregion

    #region Local variables

    /// <summary>
    /// Adds an instruction that loads or stores a local variable, or ret.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="offset"></param>
    /// <param name="localIndex"></param>
    void AddLocalAccess(OpCode opCode, BytecodeOffset offset, int localIndex)
    {
        // values of type long and double take two local variables
        var isCategory2 = opCode is OpCode.Lload or OpCode.Dload or OpCode.Lstore or OpCode.Dstore;
        CheckLocalIndex(offset, isCategory2 ? localIndex + 1 : localIndex);

        _builder.Add(JvmInstruction.CreateLocalAccess(opCode, offset, localIndex));
        if (localIndex == 0 && opCode is >= OpCode.Istore and <= OpCode.Astore)
            _builder.StoresIntoLocal0 = true;
    }

    /// <summary>
    /// Adds an instruction whose opcode contains the index of the local variable, such as iload_1. There are four of them for each type.
    /// </summary>
    /// <param name="first">The general form for the type int. Those for the other types follow it.</param>
    /// <param name="offset"></param>
    /// <param name="number">The number of the opcode among those with a local variable.</param>
    void AddLocalAccessInOpCode(OpCode first, BytecodeOffset offset, int number) => AddLocalAccess((OpCode)((int)first + number / 4), offset, number % 4);

    /// <summary>
    /// Throws if the method doesn't have a local variable.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="localIndex"></param>
    void CheckLocalIndex(BytecodeOffset offset, int localIndex)
    {
        if (localIndex >= _maxLocals)
            throw new BytecodeVerificationException(offset, $"Illegal local variable number {localIndex}");
    }

    #endregion

    #region Control flow

    /// <summary>
    /// Notes that the method contains jsr or ret, and throws if the version of the class file doesn't allow them any more.
    /// </summary>
    /// <param name="offset"></param>
    void NoteSubroutine(BytecodeOffset offset)
    {
        if (_version >= ClassFormatVersion.Java7)
            throw new BytecodeVerificationException(offset, "jsr and ret are not supported by this class file version");

        _builder.HasSubroutines = true;
    }

    /// <summary>
    /// Adds a switch. The canonical form is that of lookupswitch, whose keys have to be sorted.
    /// </summary>
    /// <param name="instruction"></param>
    void AddSwitch(in InstructionReader instruction)
    {
        var offset = instruction.Offset;

        // only class files before Java 7 have this constraint
        if (_version < ClassFormatVersion.Java7 && !instruction.HasZeroPadding)
            throw new BytecodeVerificationException(offset, "Nonzero padding byte in lookupswitch or tableswitch");

        var first = AddSwitchTarget(0, instruction.DefaultTarget);
        var count = instruction.CaseCount;
        var previousKey = 0;
        for (var i = 0; i < count; i++)
        {
            var (key, target) = instruction.GetCase(i);
            if (i > 0 && key <= previousKey)
                throw new BytecodeVerificationException(offset, "Bad lookupswitch instruction, the keys are not sorted");

            AddSwitchTarget(key, target);
            previousKey = key;
        }

        _builder.Add(JvmInstruction.CreateSwitch(offset, first, count));
    }

    /// <summary>
    /// Adds a branch with a single target.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="offset"></param>
    /// <param name="target"></param>
    void AddBranch(OpCode opCode, BytecodeOffset offset, BytecodeOffset target)
    {
        var index = _builder.AddBranch(JvmInstruction.CreateBranch(opCode, offset, target: 0));
        _branches.Add((index, target));
    }

    /// <summary>
    /// Adds a target of a switch.
    /// </summary>
    /// <param name="key"></param>
    /// <param name="target"></param>
    /// <returns>Its index among all switch targets.</returns>
    int AddSwitchTarget(int key, BytecodeOffset target)
    {
        _switchTargets.Add(target);
        return _builder.AddSwitchTarget(key, target: 0);
    }

    /// <summary>
    /// Sets the targets of all branches and switches to the indexes of the instructions that they lead to.
    /// </summary>
    void ResolveBranchTargets()
    {
        foreach (var (index, target) in _branches.AsSpan())
            _builder.SetBranchTarget(index, GetBranchTarget(target));

        for (var i = 0; i < _switchTargets.Count; i++)
            _builder.SetSwitchTarget(i, GetBranchTarget(_switchTargets[i]));
    }

    /// <summary>
    /// Gets the index of the instruction that a branch to a bytecode offset leads to.
    /// </summary>
    /// <param name="offset"></param>
    /// <returns></returns>
    int GetBranchTarget(BytecodeOffset offset)
    {
        var index = FindInstruction(offset);
        if (index < 0)
            throw new BytecodeVerificationException(offset, "Illegal target of jump or branch");

        return index;
    }

    /// <summary>
    /// Finds the instruction that starts at a bytecode offset. Returns -1 if there is none. The end of the code isn't an instruction.
    /// </summary>
    /// <param name="offset"></param>
    /// <returns></returns>
    int FindInstruction(BytecodeOffset offset) => JvmCode.FindInstruction(_builder.Instructions.Slice(0, InstructionCount), offset);

    /// <summary>
    /// Gets the number of instructions of the method, when all of them have been decoded.
    /// </summary>
    int InstructionCount => _builder.Instructions.Length - 1;

    /// <summary>
    /// Decodes the exception table.
    /// </summary>
    /// <returns></returns>
    JvmExceptionTableEntry[] DecodeExceptionTable()
    {
        var table = _context.GetExceptionTable(_method);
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
        var start = FindInstruction(new(entry.StartOffset));
        if (start < 0)
            throw new MalformedAttributeException(new(entry.StartOffset), $"Illegal exception table start_pc {entry.StartOffset}");

        // an entry may extend up to the end of the code
        var end = entry.EndOffset == _context.GetCode(_method).Length ? InstructionCount : FindInstruction(new(entry.EndOffset));
        if (end < 0)
            throw new MalformedAttributeException(new(entry.EndOffset), $"Illegal exception table end_pc {entry.EndOffset}");

        if (start >= end)
            throw new MalformedAttributeException(new(entry.StartOffset), "Invalid exception table range");

        var handler = FindInstruction(new(entry.HandlerOffset));
        if (handler < 0)
            throw new MalformedAttributeException(new(entry.HandlerOffset), $"Illegal exception table handler_pc {entry.HandlerOffset}");

        return new(start, end, handler, entry.CatchType.Slot);
    }

    #endregion

}
