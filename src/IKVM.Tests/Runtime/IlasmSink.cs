using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection.Emit;
using System.Runtime.InteropServices;
using System.Text;

using IKVM.Attributes;
using IKVM.Runtime;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Writes the code that a <see cref="FakeCodeEmitter"/> replays as text in a subset of ILASM.
/// </summary>
/// <remarks>
/// The text holds what the emitter decided on, before an <see cref="ILGenerator"/> encodes it: it has no offsets, no max
/// stack, and none of the short forms and 'leave' instructions that an <see cref="ILGenerator"/> chooses.
/// Floating-point numbers are written as their bits, because .NET Framework formats them differently. So the text of a
/// method is the same on every framework.
///
/// The sink refuses an operand that the opcode doesn't take, a label that is marked twice or never, and exception blocks and
/// scopes that aren't complete. It doesn't check the evaluation stack, the arguments or where a branch goes, so a listing is
/// no proof that the code is valid.
/// </remarks>
struct IlasmSink : ICodeSink<FakeClrType, FakeClrField, FakeClrMethod>
{

    /// <summary>
    /// Replays the code in <paramref name="il"/> and writes it as the body of <paramref name="method"/>.
    /// </summary>
    public static string Write(FakeClrMethod method, FakeCodeEmitter il)
    {
        var sink = new IlasmSink();
        il.DoEmit(ref sink);
        return sink.GetText(method, il.GetLineNumberTable());
    }

    const string EndOfScope = "// end scope";

    readonly List<(int Depth, string Text, int Instruction)> _lines = new();
    readonly Dictionary<CodeEmitterLabel, string> _labels = new();
    readonly HashSet<CodeEmitterLabel> _marked = new();
    readonly Dictionary<CodeEmitterLocal<FakeClrType>, string> _locals = new();
    readonly List<string> _localDeclarations = new();

    // the open exception blocks, each with whether it has a handler
    readonly Stack<bool> _blocks = new();
    int _scopes;
    int _instructions;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public IlasmSink()
    {
        _scopes = 0;
        _instructions = 0;
    }

    /// <summary>
    /// Gets the number of instructions so far, which the line number table then has in place of offsets.
    /// </summary>
    public readonly int ILOffset => _instructions;

    public void Emit(OpCode opcode)
    {
        // which is also how an operand that is null is replayed
        if (opcode.OperandType != OperandType.InlineNone)
            throw new InvalidOperationException($"{opcode} has no operand.");

        Add(opcode, null, OperandType.InlineNone);
    }

    public void Emit(OpCode opcode, byte arg) => Add(opcode, arg, OperandType.ShortInlineVar, OperandType.ShortInlineI, OperandType.ShortInlineBrTarget);

    public void Emit(OpCode opcode, sbyte arg) => Add(opcode, arg, OperandType.ShortInlineI, OperandType.ShortInlineBrTarget);

    public void Emit(OpCode opcode, short arg) => Add(opcode, arg, OperandType.InlineVar);

    public void Emit(OpCode opcode, int arg) => Add(opcode, arg, OperandType.InlineI);

    public void Emit(OpCode opcode, long arg) => Add(opcode, arg, OperandType.InlineI8);

    public void Emit(OpCode opcode, float arg) => Add(opcode, "float32(0x" + BitConverter.ToInt32(BitConverter.GetBytes(arg), 0).ToString("X8") + ")", OperandType.ShortInlineR);

    public void Emit(OpCode opcode, double arg) => Add(opcode, "float64(0x" + BitConverter.DoubleToInt64Bits(arg).ToString("X16") + ")", OperandType.InlineR);

    public void Emit(OpCode opcode, string arg) => Add(opcode, "\"" + ILFormatter.Escape(arg) + "\"", OperandType.InlineString);

    public void Emit(OpCode opcode, FakeClrType type) => Add(opcode, type.Operand, OperandType.InlineType, OperandType.InlineTok);

    public void Emit(OpCode opcode, FakeClrMethod method) => Add(opcode, method, OperandType.InlineMethod, OperandType.InlineTok);

    public void Emit(OpCode opcode, FakeClrField field) => Add(opcode, field, OperandType.InlineField, OperandType.InlineTok);

    public void Emit(OpCode opcode, CodeEmitterLocal<FakeClrType> local)
    {
        // a temporary local is declared by its first use
        if (_locals.ContainsKey(local) == false)
            DeclareLocal(local);

        Add(opcode, _locals[local], OperandType.InlineVar);
    }

    public void Emit(OpCode opcode, CodeEmitterLabel label) => Add(opcode, GetName(label), OperandType.InlineBrTarget, OperandType.ShortInlineBrTarget);

    public void Emit(OpCode opcode, CodeEmitterLabel[] labels) => Add(opcode, "(" + string.Join(", ", labels.Select(GetName)) + ")", OperandType.InlineSwitch);

    public void EmitCalli(OpCode opcode, CallingConvention unmanagedCallConv, FakeClrType returnType, FakeClrType[] parameterTypes) => throw new NotSupportedException();

    public void DeclareLocal(CodeEmitterLocal<FakeClrType> local)
    {
        // not its name in the debugging symbols, because scopes give it that, and each can give it another one
        _locals[local] = "V_" + _localDeclarations.Count;
        _localDeclarations.Add(local.LocalType + " " + _locals[local]);
    }

    public void SetLocalSymInfo(CodeEmitterLocal<FakeClrType> local, string name)
    {
        if (_locals.TryGetValue(local, out var declared) == false)
            throw new InvalidOperationException($"{name} names a local that is not declared.");

        // an ILGenerator without an open scope names a local in the whole method, but not once there was a scope
        if (_scopes == 0 && _lines.Any(i => i.Text == EndOfScope))
            throw new InvalidOperationException($"{name} names a local after the last scope.");

        Add("// " + declared + " is " + name);
    }

    public void MarkLabel(CodeEmitterLabel label)
    {
        if (_marked.Add(label) == false)
            throw new InvalidOperationException($"{GetName(label)} is marked twice.");

        _lines.Add((_blocks.Count, GetName(label) + ":", -1));
    }

    public void BeginScope()
    {
        // not in braces, because a scope can end in the middle of an exception block
        _scopes++;
        Add("// begin scope");
    }

    public void EndScope()
    {
        if (--_scopes < 0)
            throw new InvalidOperationException("A scope ends that did not begin.");

        Add(EndOfScope);
    }

    public void MarkSequencePoint(int line) => Add("// sequence point at line " + line);

    public void BeginExceptionBlock()
    {
        Add(".try");
        Add("{");
        _blocks.Push(false);
    }

    public void BeginCatchBlock(FakeClrType exceptionType) => BeginHandler("catch " + exceptionType.Operand);

    public void BeginFaultBlock() => BeginHandler("fault");

    public void BeginFinallyBlock() => BeginHandler("finally");

    void BeginHandler(string text)
    {
        if (_blocks.Count == 0)
            throw new InvalidOperationException("A handler begins outside an exception block.");

        _blocks.Pop();
        Add("}");
        Add(text);
        Add("{");
        _blocks.Push(true);
    }

    public void EndExceptionBlock()
    {
        if (_blocks.Count == 0)
            throw new InvalidOperationException("An exception block ends that did not begin.");
        if (_blocks.Pop() == false)
            throw new InvalidOperationException("An exception block has no handler.");

        Add("}");
    }

    void Add(OpCode opcode, object operand, params OperandType[] operandTypes)
    {
        // an ILGenerator writes the operand whatever the opcode takes
        if (operandTypes.Contains(opcode.OperandType) == false)
            throw new InvalidOperationException($"{opcode} does not take the operand {operand}.");

        _lines.Add((_blocks.Count + 1, operand == null ? opcode.Name : opcode.Name + " " + Convert.ToString(operand, CultureInfo.InvariantCulture), _instructions));
        _instructions++;
    }

    readonly void Add(string text)
    {
        _lines.Add((_blocks.Count + 1, text, -1));
    }

    /// <summary>
    /// Gets the name of a label, numbered in the order in which the replay meets them.
    /// </summary>
    readonly string GetName(CodeEmitterLabel label)
    {
        if (_labels.TryGetValue(label, out var name) == false)
            _labels.Add(label, name = "L" + _labels.Count);

        return name;
    }

    readonly string GetText(FakeClrMethod method, byte[] lineNumberTable)
    {
        if (_blocks.Count != 0 || _scopes != 0)
            throw new InvalidOperationException("An exception block or a scope does not end.");

        foreach (var label in _labels)
            if (_marked.Contains(label.Key) == false)
                throw new InvalidOperationException($"{label.Value} is not marked.");

        var text = new StringBuilder();
        text.Append(".method ").Append(method.IsStatic ? "static " : "").Append(method).Append("\n{\n");
        if (_localDeclarations.Count != 0)
            text.Append("  .locals init (").Append(string.Join(", ", _localDeclarations)).Append(")\n");

        var lineNumbers = lineNumberTable == null ? null : new LineNumberTableAttribute(lineNumberTable);
        var currentLineNumber = -1;
        foreach (var line in _lines)
        {
            var lineNumber = lineNumbers == null || line.Instruction < 0 ? -1 : lineNumbers.GetLineNumber(line.Instruction);
            if (lineNumber >= 0 && lineNumber != currentLineNumber)
            {
                text.Append(' ', line.Depth * 2).Append(".line ").Append(lineNumber).Append('\n');
                currentLineNumber = lineNumber;
            }

            text.Append(' ', line.Depth * 2).Append(line.Text).Append('\n');
        }

        return text.Append("}\n").ToString();
    }

}
