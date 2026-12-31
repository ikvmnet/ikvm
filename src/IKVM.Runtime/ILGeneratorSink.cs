using System;
using System.Diagnostics.SymbolStore;
using System.Runtime.InteropServices;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

/// <summary>
/// Writes the replay of a <see cref="CodeEmitter"/> to an <see cref="ILGenerator"/>: each member makes the generator's call
/// of the same name.
/// </summary>
readonly struct ILGeneratorSink : ICodeSink<Type, FieldInfo, MethodBase>
{

    readonly ILGenerator _il;
    readonly ISymbolDocumentWriter _symbols;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="il">The generator to write to.</param>
    /// <param name="symbols">The document that sequence points refer to, or <c>null</c> to mark none. Only the
    /// generators of .NET Framework and IKVM.Reflection mark sequence points.</param>
    internal ILGeneratorSink(ILGenerator il, ISymbolDocumentWriter symbols)
    {
        _il = il;
        _symbols = symbols;
    }

    /// <inheritdoc />
    public int ILOffset => _il.ILOffset;

    /// <inheritdoc />
    public void Emit(OpCode opcode) => _il.Emit(opcode);

    /// <inheritdoc />
    public void Emit(OpCode opcode, byte arg) => _il.Emit(opcode, arg);

    /// <inheritdoc />
    public void Emit(OpCode opcode, sbyte arg) => _il.Emit(opcode, arg);

    /// <inheritdoc />
    public void Emit(OpCode opcode, short arg) => _il.Emit(opcode, arg);

    /// <inheritdoc />
    public void Emit(OpCode opcode, int arg) => _il.Emit(opcode, arg);

    /// <inheritdoc />
    public void Emit(OpCode opcode, long arg) => _il.Emit(opcode, arg);

    /// <inheritdoc />
    public void Emit(OpCode opcode, float arg) => _il.Emit(opcode, arg);

    /// <inheritdoc />
    public void Emit(OpCode opcode, double arg) => _il.Emit(opcode, arg);

    /// <inheritdoc />
    public void Emit(OpCode opcode, string arg) => _il.Emit(opcode, arg);

    /// <inheritdoc />
    public void Emit(OpCode opcode, Type type) => _il.Emit(opcode, type);

    /// <inheritdoc />
    public void Emit(OpCode opcode, MethodBase method)
    {
        // the generator has an overload for each; methods are the common case
        if (method is MethodInfo mi)
            _il.Emit(opcode, mi);
        else
            _il.Emit(opcode, (ConstructorInfo)method);
    }

    /// <inheritdoc />
    public void Emit(OpCode opcode, FieldInfo field) => _il.Emit(opcode, field);

    /// <inheritdoc />
    public void Emit(OpCode opcode, CodeEmitterLocal<Type> local)
    {
        // it's a temporary local that is only allocated on-demand
        local.Builder ??= _il.DeclareLocal(local.LocalType);
        _il.Emit(opcode, local.Builder);
    }

    /// <inheritdoc />
    public void Emit(OpCode opcode, CodeEmitterLabel label) => _il.Emit(opcode, label.Label);

    /// <inheritdoc />
    public void Emit(OpCode opcode, CodeEmitterLabel[] labels)
    {
        var real = new Label[labels.Length];
        for (int i = 0; i < labels.Length; i++)
            real[i] = labels[i].Label;

        _il.Emit(opcode, real);
    }

    /// <inheritdoc />
    public void EmitCalli(OpCode opcode, CallingConventions callingConvention, Type returnType, Type[] parameterTypes) => _il.EmitCalli(opcode, callingConvention, returnType, parameterTypes, null);

    /// <inheritdoc />
    public void EmitCalli(OpCode opcode, CallingConvention unmanagedCallConv, Type returnType, Type[] parameterTypes) => _il.EmitCalli(opcode, unmanagedCallConv, returnType, parameterTypes);

    /// <inheritdoc />
    public void DeclareLocal(CodeEmitterLocal<Type> local)
    {
        local.Builder = _il.DeclareLocal(local.LocalType);

#if NETFRAMEWORK || IMPORTER
        if (local.Name != null)
            local.Builder.SetLocalSymInfo(local.Name);
#endif
    }

    /// <inheritdoc />
    public void MarkLabel(CodeEmitterLabel label) => _il.MarkLabel(label.Label);

    /// <inheritdoc />
    public void BeginScope() => _il.BeginScope();

    /// <inheritdoc />
    public void EndScope() => _il.EndScope();

    /// <inheritdoc />
    public void MarkSequencePoint(int line)
    {
        // MarkSequencePoint does not exist in Core, but does exist in Framework and IKVM.Reflection
#if NETFRAMEWORK || IMPORTER
        if (_symbols != null)
            _il.MarkSequencePoint(_symbols, line, 0, line + 1, 0);
#endif
    }

    /// <inheritdoc />
    public void BeginExceptionBlock() => _il.BeginExceptionBlock();

    /// <inheritdoc />
    public void BeginCatchBlock(Type exceptionType) => _il.BeginCatchBlock(exceptionType);

    /// <inheritdoc />
    public void BeginFaultBlock() => _il.BeginFaultBlock();

    /// <inheritdoc />
    public void BeginFinallyBlock() => _il.BeginFinallyBlock();

    /// <inheritdoc />
    public void EndExceptionBlock() => _il.EndExceptionBlock();

}
