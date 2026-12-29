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
    internal ReadOnlySpan<byte> CodeBytes
    {
        get
        {
            if (code._codeAttribute is not { } attribute)
                return default;

            return attribute.Code.IsSingleSegment ? attribute.Code.First.Span : attribute.Code.ToArray();
        }
    }

    /// <summary>
    /// Gets the exception table with its bytecode offsets.
    /// </summary>
    internal ExceptionHandlerTable ExceptionHandlers => code._codeAttribute is { } attribute ? attribute.ExceptionTable : ExceptionHandlerTable.Empty;

    /// <summary>
    /// Gets the content of the StackMapTable attribute, or <c>null</c> if there is none. Older class files have none that means anything.
    /// </summary>
    /// <exception cref="ClassFormatException">There are several.</exception>
    internal ReadOnlySequence<byte>? StackMapTableBytes
    {
        get
        {
            if (ClassFile.Version < ClassFormatVersion.Java6 || code._codeAttribute is not { } attribute)
                return null;

            ReadOnlySequence<byte>? found = null;
            foreach (var table in attribute.Attributes)
            {
                if (ClassFile.GetConstantPoolUtf8String(table.Name) != AttributeName.StackMapTable)
                    continue;

                if (found != null)
                    throw new ClassFormatException("{0} (Duplicate StackMapTable attribute)", ClassFile.Name);

                found = table.Data;
            }

            return found;
        }
    }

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
                MarkFrameConstants(table);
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
    void MarkFrameConstants(in ReadOnlySequence<byte> stackMapTable)
    {
        var reader = new ClassFormatReader(stackMapTable);
        for (int count = StackMapTable.ReadU2(ref reader); count > 0; count--)
        {
            var frameType = StackMapTable.ReadU1(ref reader);
            if (frameType >= StackMapTable.SameLocalsOneStackItemFrameExtended)
                StackMapTable.ReadU2(ref reader);    // offset_delta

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
                    MarkTypeConstants(ref reader, StackMapTable.ReadU2(ref reader));
                    MarkTypeConstants(ref reader, StackMapTable.ReadU2(ref reader));
                    break;
            }
        }
    }

    /// <summary>
    /// Marks the classes among the next types of a stack map frame.
    /// </summary>
    /// <param name="reader"></param>
    /// <param name="count">The number of types.</param>
    void MarkTypeConstants(ref ClassFormatReader reader, int count)
    {
        for (; count > 0; count--)
            switch ((VerificationTypeInfoKind)StackMapTable.ReadU1(ref reader))
            {
                case VerificationTypeInfoKind.Object:
                    ClassFile.MarkLinkRequiredConstantPoolItem(StackMapTable.ReadU2(ref reader));
                    break;
                case VerificationTypeInfoKind.Uninitialized:
                    StackMapTable.ReadU2(ref reader);    // the offset of the instruction new
                    break;
            }
    }

}
