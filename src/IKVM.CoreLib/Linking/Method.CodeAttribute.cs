using System;
using System.Buffers;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Linking;

/// <remarks>
/// The Code attribute as it is in the class file (JVMS 4.7.3). Its content is only there with <see cref="ClassFileParseOptions.Compiler2"/>.
/// </remarks>
partial class Method<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// Gets the bytes of the instructions. There are none if the method has no code.
    /// </summary>
    internal ReadOnlySpan<byte> CodeBytes => code._codeAttribute is { } attribute ? GetMemory(attribute.Code).Span : default;

    /// <summary>
    /// Gets the exception table with its bytecode offsets.
    /// </summary>
    internal ExceptionHandlerTable ExceptionHandlers => code._codeAttribute is { } attribute ? attribute.ExceptionTable : ExceptionHandlerTable.Empty;

    /// <summary>
    /// Gets the content of the StackMapTable attribute, or <c>null</c> if there is none. Older class files have none that means anything.
    /// </summary>
    /// <exception cref="ClassFormatException">There are several.</exception>
    internal ReadOnlyMemory<byte>? StackMapTableBytes
    {
        get
        {
            if (ClassFile.Version < ClassFormatVersion.Java6 || code._codeAttribute is not { } attribute)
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

    /// <summary>
    /// Gets bytes of the class file in one piece.
    /// </summary>
    /// <param name="bytes"></param>
    /// <returns></returns>
    static ReadOnlyMemory<byte> GetMemory(in ReadOnlySequence<byte> bytes) => bytes.IsSingleSegment ? bytes.First : bytes.ToArray();

    /// <summary>
    /// Marks everything that the code refers to, so that it is linked. From the verification on no class may be loaded, because that could execute
    /// Java code. The constants of the exception table are marked already.
    /// </summary>
    /// <exception cref="ClassFormatException"></exception>
    void MarkCodeConstants()
    {
        var stackMapTable = StackMapTableBytes;

        try
        {
            MarkInstructionConstants();
            if (stackMapTable is { } table)
                MarkFrameConstants(table.Span);
        }
        catch (Exception e) when (e is BytecodeVerificationException or MalformedAttributeException)
        {
            // the analyzer will find the same error, which only concerns the method
        }
    }

    /// <summary>
    /// Marks the constants that the instructions refer to.
    /// </summary>
    void MarkInstructionConstants()
    {
        var reader = new InstructionReader(CodeBytes);
        while (reader.Read())
            if (reader.HasConstant)
                ClassFile.MarkLinkRequiredConstantPoolItem(reader.ConstantIndex);
    }

    /// <summary>
    /// Marks the classes that the stack map frames name.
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

}
