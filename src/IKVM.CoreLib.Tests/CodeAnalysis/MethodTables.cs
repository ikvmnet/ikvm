using System;
using System.Collections.Generic;
using System.Linq;

using IKVM.ByteCode;
using IKVM.ByteCode.Buffers;
using IKVM.ByteCode.Encoding;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// What the Code attribute of a method contains beside the instructions.
/// </summary>
/// <param name="code"></param>
/// <param name="constants"></param>
sealed class MethodTables(CodeBuilder code, ConstantBuilder constants)
{

    readonly List<Func<(ushort StartOffset, ushort EndOffset, ushort HandlerOffset, ConstantHandle CatchType)>> _handlers = [];
    readonly List<(ushort Offset, StackMapType[] Locals, StackMapType[] Stack)> _frames = [];
    readonly List<(LabelHandle Start, ushort Line)> _lines = [];
    readonly List<(LabelHandle Start, LabelHandle End, Utf8ConstantHandle Name, ushort Index)> _variables = [];

    /// <summary>
    /// Adds an entry to the exception table.
    /// </summary>
    /// <param name="start">The first instruction that is protected.</param>
    /// <param name="end">The first one that isn't any more.</param>
    /// <param name="handler"></param>
    /// <param name="className">The class of the exceptions, or <c>null</c> for all of them.</param>
    public void Catch(LabelHandle start, LabelHandle end, LabelHandle handler, string? className = null) => Catch(start, end, handler, className == null ? ClassConstantHandle.Nil : constants.GetOrAddClass(className));

    /// <summary>
    /// Adds an entry with any constant to the exception table.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="end"></param>
    /// <param name="handler"></param>
    /// <param name="catchType"></param>
    public void Catch(LabelHandle start, LabelHandle end, LabelHandle handler, ConstantHandle catchType) => _handlers.Add(() => (code.GetLabelOffset(start), code.GetLabelOffset(end), code.GetLabelOffset(handler), catchType));

    /// <summary>
    /// Adds an entry to the exception table whose offsets don't have to be those of instructions.
    /// </summary>
    /// <param name="startOffset"></param>
    /// <param name="endOffset"></param>
    /// <param name="handlerOffset"></param>
    public void Catch(int startOffset, int endOffset, int handlerOffset) => _handlers.Add(() => ((ushort)startOffset, (ushort)endOffset, (ushort)handlerOffset, ClassConstantHandle.Nil));

    /// <summary>
    /// Adds a stack map frame at the current end of the code.
    /// </summary>
    /// <param name="locals"></param>
    /// <param name="stack">The types on the operand stack, the bottom first.</param>
    public void Frame(StackMapType[] locals, params StackMapType[] stack) => _frames.Add((code.Offset, locals, stack));

    /// <summary>
    /// Gets or sets the content of the StackMapTable attribute, for tests about the format itself. Otherwise the content comes from
    /// <see cref="Frame"/>.
    /// </summary>
    public byte[]? StackMapTable { get; set; }

    /// <summary>
    /// Lets a line of the source begin at the current end of the code.
    /// </summary>
    /// <param name="line"></param>
    public void Line(int line)
    {
        code.DefineLabel(out var start).MarkLabel(start);
        Line(line, start);
    }

    /// <summary>
    /// Adds an entry to the line number table. The entries stay in the order in which they are added.
    /// </summary>
    /// <param name="line"></param>
    /// <param name="start">The first instruction of the line.</param>
    public void Line(int line, LabelHandle start) => _lines.Add((start, (ushort)line));

    /// <summary>
    /// Gives a local variable a name.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="index"></param>
    /// <param name="start">The first instruction at which it has the name.</param>
    /// <param name="end">The first one at which it hasn't any more.</param>
    public void Name(string name, int index, LabelHandle start, LabelHandle end) => Name(constants.GetOrAddUtf8(name), index, start, end);

    /// <summary>
    /// Gives a local variable any constant as its name.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="index"></param>
    /// <param name="start">The first instruction at which it has the name.</param>
    /// <param name="end">The first one at which it hasn't any more.</param>
    public void Name(ConstantHandle name, int index, LabelHandle start, LabelHandle end) => _variables.Add((start, end, new Utf8ConstantHandle(name.Slot), (ushort)index));

    /// <summary>
    /// Writes the exception table.
    /// </summary>
    /// <param name="encoder"></param>
    public void WriteExceptionTable(ExceptionTableEncoder encoder)
    {
        // the offsets of the labels are only known now
        foreach (var getHandler in _handlers)
        {
            var (startOffset, endOffset, handlerOffset, catchType) = getHandler();
            encoder.Exception(startOffset, endOffset, handlerOffset, new ClassConstantHandle(catchType.Slot));
        }
    }

    /// <summary>
    /// Adds the attributes of the Code attribute.
    /// </summary>
    /// <param name="attributes"></param>
    public void AddAttributes(AttributeTableBuilder attributes)
    {
        if (StackMapTable != null || _frames.Count > 0)
            attributes.Attribute("StackMapTable", StackMapTable ?? GetFrames());

        if (_lines.Count > 0)
            attributes.LineNumberTable(e =>
            {
                foreach (var (start, line) in _lines)
                    e.LineNumber(code.GetLabelOffset(start), line);
            });

        if (_variables.Count > 0)
            attributes.LocalVariableTable(e =>
            {
                foreach (var (start, end, name, index) in _variables)
                    e.LocalVariable(code.GetLabelOffset(start), (ushort)(code.GetLabelOffset(end) - code.GetLabelOffset(start)), name, constants.GetOrAddUtf8("I"), index);
            });
    }

    /// <summary>
    /// Gets the content of the StackMapTable attribute, in which each frame says everything.
    /// </summary>
    /// <returns></returns>
    byte[] GetFrames()
    {
        var bytes = new List<byte>();
        writeUInt16(_frames.Count);
        var previousOffset = -1;
        foreach (var (offset, locals, stack) in _frames)
        {
            bytes.Add(byte.MaxValue);                       // full_frame
            writeUInt16(offset - previousOffset - 1);
            previousOffset = offset;

            foreach (var types in new[] { locals, stack })
            {
                writeUInt16(types.Length);
                foreach (var type in types)
                    type.Write(value => bytes.Add((byte)value), writeUInt16, code, constants);
            }
        }

        return bytes.ToArray();

        void writeUInt16(int value)
        {
            bytes.Add((byte)(value >> 8));
            bytes.Add((byte)value);
        }
    }

}
