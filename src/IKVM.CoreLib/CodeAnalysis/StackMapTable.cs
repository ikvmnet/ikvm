using System;
using System.Buffers;
using System.Collections.Generic;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Decodes the StackMapTable attribute, in which the class file declares the types of the local variables and of the values on the operand
/// stack at all branch targets (JVMS 4.7.4).
/// </summary>
static class StackMapTable
{

    /// <summary>
    /// The highest type of a same_frame, which has the same local variables as the frame before and an empty stack.
    /// </summary>
    public const byte LastSameFrame = 63;

    /// <summary>
    /// The highest type of a same_locals_1_stack_item_frame, which has the same local variables and one value on the stack.
    /// </summary>
    public const byte LastSameLocalsOneStackItemFrame = 127;

    /// <summary>
    /// The type of a same_locals_1_stack_item_frame_extended.
    /// </summary>
    public const byte SameLocalsOneStackItemFrameExtended = 247;

    /// <summary>
    /// The highest type of a chop_frame, which has fewer local variables than the frame before.
    /// </summary>
    public const byte LastChopFrame = 250;

    /// <summary>
    /// The type of a same_frame_extended.
    /// </summary>
    public const byte SameFrameExtended = 251;

    /// <summary>
    /// The highest type of an append_frame, which has additional local variables.
    /// </summary>
    public const byte LastAppendFrame = 254;

    /// <summary>
    /// The type of a full_frame, which declares everything.
    /// </summary>
    public const byte FullFrame = 255;

    /// <summary>
    /// Decodes the attribute.
    /// </summary>
    /// <param name="bytes"></param>
    /// <returns></returns>
    /// <exception cref="MalformedAttributeException"></exception>
    public static StackMapFrameTable Decode(ReadOnlySequence<byte> bytes)
    {
        try
        {
            var reader = new ClassFormatReader(bytes);
            if (!StackMapTableAttribute.TryRead(ref reader, out var attribute))
                throw CreateFormatException(0, "access beyond the end of attribute");

            if (reader.Remaining > 0)
                throw CreateFormatException(0, "wrong attribute size");

            return attribute.Frames;
        }
        catch (ByteCodeException e)
        {
            throw CreateFormatException(0, e.Message);
        }
    }

    /// <summary>
    /// Creates the exception for an attribute that can't be read.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="message"></param>
    /// <param name="isOutdated">Whether the attribute can be read, but doesn't fit the code.</param>
    /// <returns></returns>
    public static MalformedAttributeException CreateFormatException(int offset, string message, bool isOutdated = false) => new(offset, $"StackMapTable format error: {message}", isOutdated);

    /// <summary>
    /// Gets the constants of the classes that the frames of an attribute name. Returns none if the attribute can't be read.
    /// </summary>
    /// <param name="bytes"></param>
    /// <returns></returns>
    public static IEnumerable<int> GetClassConstants(ReadOnlySequence<byte> bytes)
    {
        StackMapFrameTable frames;
        try
        {
            frames = Decode(bytes);
        }
        catch (MalformedAttributeException)
        {
            yield break;
        }

        foreach (var frame in frames)
            foreach (var type in GetTypes(frame))
                if (type.Kind == VerificationTypeInfoKind.Object)
                    yield return type.AsObject().Class.Slot;
    }

    /// <summary>
    /// Gets the types that a frame contains.
    /// </summary>
    /// <param name="frame"></param>
    /// <returns></returns>
    static IEnumerable<VerificationTypeInfo> GetTypes(StackMapFrame frame) => frame.FrameType switch
    {
        <= LastSameFrame => [],
        <= LastSameLocalsOneStackItemFrame => [frame.AsSameLocalsOneStackMap().Stack],
        SameLocalsOneStackItemFrameExtended => [frame.AsSameLocalsOneExtendedStackMap().Stack],
        <= SameFrameExtended => [],
        <= LastAppendFrame => frame.AsAppendStackMap().Locals,
        _ => [.. frame.AsFullStackMap().Locals, .. frame.AsFullStackMap().Stack],
    };

}
