using System;
using System.Buffers;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Linking;

partial class Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// Gets the code of the method and what the class file says about it, or <c>null</c> if it has no code. This is only there with
    /// <see cref="ClassFileParseOptions.Compiler2"/>.
    /// </summary>
    internal JvmMethod? JvmMethod { get; private set; }

    /// <summary>
    /// Collects what the class file says about the code. Errors that make the whole class unusable have been found before. The stack map
    /// frames haven't been looked at yet, because errors in them only concern the method.
    /// </summary>
    /// <param name="attribute"></param>
    /// <returns></returns>
    /// <exception cref="ClassFormatException"></exception>
    JvmMethod ReadJvmMethod(in CodeAttribute attribute)
    {
        var method = new JvmMethod(attribute, GetMemory(attribute.Code))
        {
            ClassFileVersion = ClassFile.Version,
            IsStatic = IsStatic,
            IsConstructor = IsConstructor,
            IsSynchronized = IsSynchronized,
            StackMapTable = FindStackMapTable(attribute),
            LineNumberTable = LineNumberTable,
            LocalVariableTable = LocalVariableTable,
        };

        try
        {
            // From the verification on no class may be loaded, because that could execute Java code. So everything that the method refers to is
            // loaded before, when the class file is linked. The constants of the exception table are marked already.
            MarkConstants(method.Code.Span);
            if (method.StackMapTable is { } stackMapTable)
                MarkFrameConstants(stackMapTable.Span);
        }
        catch (Exception e) when (e is BytecodeVerificationException or MalformedAttributeException)
        {
            // the verifier will find the same error, which only concerns the method
        }

        return method;
    }

    /// <summary>
    /// Gets bytes of the class file in one piece.
    /// </summary>
    /// <param name="bytes"></param>
    /// <returns></returns>
    static ReadOnlyMemory<byte> GetMemory(in ReadOnlySequence<byte> bytes) => bytes.IsSingleSegment ? bytes.First : bytes.ToArray();

    /// <summary>
    /// Marks the constants that the instructions refer to, so that they are linked.
    /// </summary>
    /// <param name="code"></param>
    void MarkConstants(ReadOnlySpan<byte> code)
    {
        var reader = new InstructionReader(code);
        while (reader.Read())
            if (reader.HasConstant)
                ClassFile.MarkLinkRequiredConstantPoolItem(reader.ConstantIndex);
    }

    /// <summary>
    /// Marks the classes that the stack map frames name, so that they are linked.
    /// </summary>
    /// <param name="stackMapTable"></param>
    void MarkFrameConstants(ReadOnlySpan<byte> stackMapTable)
    {
        var reader = new StackMapFrameReader(stackMapTable);
        for (int count = reader.ReadUInt16(); count > 0; count--)
        {
            var frameType = reader.ReadByte();
            if (frameType >= StackMapTable.SameLocalsOneStackItemFrameExtended)
                reader.ReadUInt16();    // offset_delta

            switch (frameType)
            {
                case > StackMapTable.LastSameFrame and <= StackMapTable.LastSameLocalsOneStackItemFrame or StackMapTable.SameLocalsOneStackItemFrameExtended:
                    MarkTypeConstants(ref reader, 1);
                    break;
                case > StackMapTable.SameFrameExtended and <= StackMapTable.LastAppendFrame:
                    MarkTypeConstants(ref reader, frameType - StackMapTable.SameFrameExtended);
                    break;
                case StackMapTable.FullFrame:
                    // the local variables, and then the values on the operand stack
                    MarkTypeConstants(ref reader, reader.ReadUInt16());
                    MarkTypeConstants(ref reader, reader.ReadUInt16());
                    break;
            }
        }
    }

    /// <summary>
    /// Marks the classes among the next types of a stack map frame.
    /// </summary>
    /// <param name="reader"></param>
    /// <param name="count">The number of types.</param>
    void MarkTypeConstants(ref StackMapFrameReader reader, int count)
    {
        for (; count > 0; count--)
            switch ((VerificationTypeInfoKind)reader.ReadByte())
            {
                case VerificationTypeInfoKind.Object:
                    ClassFile.MarkLinkRequiredConstantPoolItem(reader.ReadUInt16());
                    break;
                case VerificationTypeInfoKind.Uninitialized:
                    reader.ReadUInt16();    // the offset of the instruction new
                    break;
            }
    }

    /// <summary>
    /// Finds the StackMapTable attribute. Older class files have none that means anything.
    /// </summary>
    /// <param name="attribute"></param>
    /// <returns></returns>
    /// <exception cref="ClassFormatException"></exception>
    ReadOnlyMemory<byte>? FindStackMapTable(in CodeAttribute attribute)
    {
        if (ClassFile.Version < ClassFormatVersion.Java6)
            return null;

        ReadOnlyMemory<byte>? found = null;
        foreach (var table in attribute.Attributes)
        {
            if (ClassFile.GetConstantPoolUtf8String(table.Name) != AttributeName.StackMapTable)
                continue;

            if (found != null)
                throw new ClassFormatException("{0} (Duplicate StackMapTable attribute)", ClassFile.Name);

            found = GetMemory(table.Data);
        }

        return found;
    }

}
