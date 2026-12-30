using System;
using System.Runtime.InteropServices;

#if IMPORTER
using System.Collections.Generic;

using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

/// <summary>
/// A code emitter that hands every instruction to the <see cref="ILGenerator"/> at once.
/// </summary>
/// <remarks>
/// The types and members of the runtime write their code into a <see cref="CodeEmitter"/>. With this one they write straight into the
/// method. Only a box instruction is held back until the next instruction is known: a method that returns a value type of .NET boxes its
/// result, and the next one often unboxes it at once. Nothing is optimized afterwards, except that ikvmc gives branches the short form at the
/// end.
/// </remarks>
sealed class DirectCodeEmitter : CodeEmitter
{

    readonly ILGenerator _il;

    /// <summary>
    /// Whether the JIT may optimize the code. In other code each line has a nop of its own, at which a debugger can stop. In optimized code that would only do
    /// harm, because the JIT counts the bytes of a method when it decides whether to inline it.
    /// </summary>
    readonly bool _isOptimized;

    /// <summary>
    /// The line of the source that the next instruction comes from, or -1 if it is unknown.
    /// </summary>
    int _line = -1;

    /// <summary>
    /// The <see cref="_line"/> of the instruction that has been written last.
    /// </summary>
    int _recordedLine = -1;

    /// <summary>
    /// The first line that has been set, or -1 if there was none. A debugger can only step into a method if its first instruction has a line.
    /// </summary>
    int _firstLine = -1;

#if IMPORTER

    /// <summary>
    /// The offsets at which another line of the source begins. The code can still move up when branches get the short form.
    /// </summary>
    readonly List<(int Offset, int Line)> _lines = [];

#endif

    /// <summary>
    /// The type of a box instruction that hasn't been written yet, or <c>null</c> if there is none.
    /// </summary>
    Type _boxedType;

    /// <summary>
    /// The label that the last conditional branch leads to, or <c>null</c> if there was none.
    /// </summary>
    CodeEmitterLabel _branchTarget;

    /// <summary>
    /// The offset after the last conditional branch.
    /// </summary>
    int _branchEnd;

    /// <summary>
    /// Where the last exception block ended, or -1 if there was none.
    /// </summary>
    int _blockEnd = -1;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="il"></param>
    /// <param name="isOptimized">Whether the JIT may optimize the code.</param>
    public DirectCodeEmitter(RuntimeContext context, ILGenerator il, bool isOptimized) :
        base(context, il, buffers: false)
    {
        _il = il;
        _isOptimized = isOptimized;
    }

    /// <summary>
    /// Ends the method. All instructions have been written already.
    /// </summary>
    internal override void DoEmit()
    {
        // A method of map.xml can end with an exception block that is never left. The generator writes a branch to the place after it anyway,
        // which has to lead somewhere.
        if (_blockEnd == _il.ILOffset)
        {
            _il.Emit(OpCodes.Ldnull);
            _il.Emit(OpCodes.Throw);
        }

#if IMPORTER
        // only now it is known how far each branch goes
        _il.ShortenBranches();
        foreach (var (offset, line) in _lines)
            AddLineNumber(_il.GetFinalOffset(offset), line);
#endif
    }

    #region Labels and local variables

    /// <inheritdoc />
    /// <remarks>
    /// A conditional branch may lead to the next instruction. If two exception blocks begin there, the JIT of .NET 9 to 11 ends the process, unless something
    /// stands between the branch and its target.
    /// </remarks>
    public override void MarkLabel(CodeEmitterLabel label)
    {
        WriteBox();
        if (label == _branchTarget && _il.ILOffset == _branchEnd)
            _il.Emit(OpCodes.Nop);

        _il.MarkLabel(label.Label);
    }

    /// <inheritdoc />
    public override CodeEmitterLocal<Type> DeclareLocal(Type type) => new(type) { Builder = _il.DeclareLocal(type) };

    /// <inheritdoc />
    /// <remarks>
    /// All conversions of a method share one local variable for each type.
    /// </remarks>
    internal override CodeEmitterLocal<Type> DeclareConversionLocal(Type type) => UnsafeAllocTempLocal(type);

    #endregion

    #region Instructions

    /// <summary>
    /// Writes what has to come before the next instruction, and records its line if it is another one than before.
    /// </summary>
    void BeginInstruction()
    {
        WriteBox();

        // an unknown line is recorded, too, or else the instruction would get that of the one before it
        if (_line != _recordedLine)
        {
#if IMPORTER
            _lines.Add((_il.ILOffset, _line));
#else
            AddLineNumber(_il.ILOffset, _line);
#endif
            if (_line > 0)
                new ILGeneratorSink(_il, Symbols).MarkSequencePoint(_line);

            _recordedLine = _line;
        }
        else if (_firstLine > 0 && _line <= 0 && _il.ILOffset == 0)
        {
            // the class file has no line for the first instruction, so a debugger shows the next one
            new ILGeneratorSink(_il, Symbols).MarkSequencePoint(_firstLine);
        }
    }

    /// <summary>
    /// Writes the box instruction that has been held back, if there is one.
    /// </summary>
    void WriteBox()
    {
        if (_boxedType != null)
            _il.Emit(OpCodes.Box, _boxedType);

        _boxedType = null;
    }

    /// <inheritdoc />
    internal override void Emit(OpCode opcode)
    {
        BeginInstruction();
        _il.Emit(opcode);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The type must not be <c>null</c> here.
    /// </remarks>
    internal override void Emit(OpCode opcode, Type type)
    {
        if (opcode == OpCodes.Unbox && _boxedType != null && IsSameType(type, _boxedType))
        {
            // the next instruction needs the address of the value, and a local variable has one, too
            _boxedType = null;
            var local = DeclareConversionLocal(type);
            Emit(OpCodes.Stloc, local);
            Emit(OpCodes.Ldloca, local);
            return;
        }

        WriteBox();
        if (opcode == OpCodes.Box)
        {
            _boxedType = type;
            return;
        }

        BeginInstruction();
        _il.Emit(opcode, type);
    }

    /// <inheritdoc />
    internal override void EmitUnboxSpecial(Type type)
    {
        // the value has just been boxed, so it isn't null
        if (_boxedType != null && IsSameType(type, _boxedType))
            _boxedType = null;
        else
            base.EmitUnboxSpecial(type);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The field must not be <c>null</c> here.
    /// </remarks>
    internal override void Emit(OpCode opcode, FieldInfo field)
    {
        BeginInstruction();
        _il.Emit(opcode, field);
    }

    /// <inheritdoc />
    /// <remarks>
    /// The method must not be <c>null</c> here.
    /// </remarks>
    internal override void Emit(OpCode opcode, MethodBase method)
    {
        BeginInstruction();

        // the generator has an overload for each
        if (method is MethodInfo methodInfo)
            _il.Emit(opcode, methodInfo);
        else
            _il.Emit(opcode, (ConstructorInfo)method);
    }

    /// <inheritdoc />
    internal override void Emit(OpCode opcode, string value)
    {
        BeginInstruction();
        _il.Emit(opcode, value);
    }

    /// <inheritdoc />
    internal override void Emit(OpCode opcode, CodeEmitterLabel label)
    {
        BeginInstruction();
        _il.Emit(opcode, label.Label);
        if (opcode.FlowControl == FlowControl.Cond_Branch)
            (_branchTarget, _branchEnd) = (label, _il.ILOffset);
    }

    /// <inheritdoc />
    internal override void Emit(OpCode opcode, CodeEmitterLocal local)
    {
        BeginInstruction();

        // a temporary local is only declared when it is used
        local.Builder ??= _il.DeclareLocal(((CodeEmitterLocal<Type>)local).LocalType);
        _il.Emit(opcode, local.Builder);
    }

    /// <inheritdoc />
    public override void EmitSwitch(CodeEmitterLabel[] labels)
    {
        var targets = new Label[labels.Length];
        for (var i = 0; i < targets.Length; i++)
            targets[i] = labels[i].Label;

        BeginInstruction();
        _il.Emit(OpCodes.Switch, targets);
    }

    /// <inheritdoc />
    internal override void EmitUnaligned(byte alignment)
    {
        BeginInstruction();
        _il.Emit(OpCodes.Unaligned, alignment);
    }

    /// <inheritdoc />
    internal override void EmitCalli(OpCode opcode, CallingConvention unmanagedCallConv, Type returnType, Type[] parameterTypes)
    {
        BeginInstruction();
        _il.EmitCalli(opcode, unmanagedCallConv, returnType, parameterTypes);
    }

    /// <inheritdoc />
    internal override void EmitMemoryBarrier() => Emit(OpCodes.Call, MemoryBarrierMethod);

    /// <inheritdoc />
    internal override void EmitMonitorEnter() => Emit(OpCodes.Call, MonitorEnterMethod);

    /// <inheritdoc />
    internal override void EmitMonitorExit() => Emit(OpCodes.Call, MonitorExitMethod);

    /// <inheritdoc />
    internal override void EmitTailCallPrevention()
    {
        Emit(OpCodes.Ldnull);
        Emit(OpCodes.Pop);
    }

    /// <inheritdoc />
    public override void EmitClearStack()
    {
        BeginInstruction();
        _il.Emit(OpCodes.Leave_S, (byte)0);
    }

    #endregion

    #region Arguments

    /// <inheritdoc />
    public override void EmitLdarg(int index)
    {
        switch (index)
        {
            case 0:
                Emit(OpCodes.Ldarg_0);
                break;
            case 1:
                Emit(OpCodes.Ldarg_1);
                break;
            case 2:
                Emit(OpCodes.Ldarg_2);
                break;
            case 3:
                Emit(OpCodes.Ldarg_3);
                break;
            default:
                EmitArgument(OpCodes.Ldarg_S, OpCodes.Ldarg, index);
                break;
        }
    }

    /// <inheritdoc />
    internal override void EmitLdarga(int index) => EmitArgument(OpCodes.Ldarga_S, OpCodes.Ldarga, index);

    /// <inheritdoc />
    public override void EmitStarg(int index) => EmitArgument(OpCodes.Starg_S, OpCodes.Starg, index);

    /// <summary>
    /// Writes an instruction with the number of an argument.
    /// </summary>
    /// <param name="shortForm">The opcode if the number fits into a byte.</param>
    /// <param name="longForm">The opcode for all others.</param>
    /// <param name="index"></param>
    void EmitArgument(OpCode shortForm, OpCode longForm, int index)
    {
        BeginInstruction();
        if (index <= byte.MaxValue)
            _il.Emit(shortForm, (byte)index);
        else
            _il.Emit(longForm, (short)index);
    }

    #endregion

    #region Constants

    /// <summary>
    /// The instructions that load the numbers from -1 to 8.
    /// </summary>
    static readonly OpCode[] s_smallNumbers =
    [
        OpCodes.Ldc_I4_M1, OpCodes.Ldc_I4_0, OpCodes.Ldc_I4_1, OpCodes.Ldc_I4_2, OpCodes.Ldc_I4_3,
        OpCodes.Ldc_I4_4, OpCodes.Ldc_I4_5, OpCodes.Ldc_I4_6, OpCodes.Ldc_I4_7, OpCodes.Ldc_I4_8,
    ];

    /// <inheritdoc />
    public override void EmitLdc_I4(int value)
    {
        BeginInstruction();
        if (value is >= -1 and <= 8)
            _il.Emit(s_smallNumbers[value + 1]);
        else if (value is >= sbyte.MinValue and <= sbyte.MaxValue)
            _il.Emit(OpCodes.Ldc_I4_S, (sbyte)value);
        else
            _il.Emit(OpCodes.Ldc_I4, value);
    }

    /// <inheritdoc />
    public override void EmitLdc_I8(long value)
    {
        // most numbers fit into fewer bytes, and the JIT looks at the size of a method before it inlines it
        if (value == (int)value || value == (uint)value)
        {
            EmitLdc_I4((int)value);
            Emit(value == (int)value ? OpCodes.Conv_I8 : OpCodes.Conv_U8);
            return;
        }

        BeginInstruction();
        _il.Emit(OpCodes.Ldc_I8, value);
    }

    /// <inheritdoc />
    public override void EmitLdc_R4(float value)
    {
        BeginInstruction();
        _il.Emit(OpCodes.Ldc_R4, value);
    }

    /// <inheritdoc />
    public override void EmitLdc_R8(double value)
    {
        BeginInstruction();
        _il.Emit(OpCodes.Ldc_R8, value);
    }

    #endregion

    #region Exception handling

    /// <inheritdoc />
    public override void BeginExceptionBlock()
    {
        WriteBox();
        _il.BeginExceptionBlock();
    }

    /// <inheritdoc />
    public override void BeginCatchBlock(Type exceptionType) => _il.BeginCatchBlock(exceptionType);

    /// <inheritdoc />
    public override void BeginFaultBlock() => _il.BeginFaultBlock();

    /// <inheritdoc />
    public override void BeginFinallyBlock() => _il.BeginFinallyBlock();

    /// <inheritdoc />
    public override void EndExceptionBlock()
    {
        _il.EndExceptionBlock();
        _blockEnd = _il.ILOffset;
    }

    #endregion

    #region Debugging information

    /// <inheritdoc />
    public override void SetLineNumber(int line)
    {
        _line = line;
        if (_firstLine == -1)
            _firstLine = line;

        if (line > 0 && Symbols != null && !_isOptimized)
        {
            // an entry that repeats the line before it gets a sequence point of its own, too, such as the body of a loop that is on one line
            _recordedLine = -1;
            Emit(OpCodes.Nop);
        }
    }

#if NETFRAMEWORK || IMPORTER

    /// <inheritdoc />
    public override void BeginScope() => _il.BeginScope();

    /// <inheritdoc />
    public override void EndScope() => _il.EndScope();

    /// <inheritdoc />
    public override void SetLocalName(CodeEmitterLocal<Type> local, string name) => local.Builder.SetLocalSymInfo(name);

#else

    /// <inheritdoc />
    /// <remarks>
    /// On .NET there is no file for debugging symbols.
    /// </remarks>
    public override void BeginScope()
    {

    }

    /// <inheritdoc />
    /// <remarks>
    /// On .NET there is no file for debugging symbols.
    /// </remarks>
    public override void EndScope()
    {

    }

    /// <inheritdoc />
    /// <remarks>
    /// On .NET there is no file for debugging symbols.
    /// </remarks>
    public override void SetLocalName(CodeEmitterLocal<Type> local, string name)
    {

    }

#endif

    #endregion

}
