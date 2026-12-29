using IKVM.ByteCode.Decoding;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The types of the frames in a StackMapTable attribute, and what reads its numbers. In the attribute the class file declares the types of the local
/// variables and of the values on the operand stack at all branch targets (JVMS 4.7.4).
/// </summary>
static class StackMapTable
{

    /// <summary>
    /// The highest type of a same_frame, which has the same local variables as the frame before and an empty stack.
    /// </summary>
    public const byte LastSameFrame = 63;

    /// <summary>
    /// The lowest type of a same_locals_1_stack_item_frame, which has the same local variables and one value on the stack.
    /// </summary>
    public const byte FirstSameLocalsOneStackItemFrame = 64;

    /// <summary>
    /// The highest type of a same_locals_1_stack_item_frame.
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
    /// Reads a number of one byte from the attribute (u1 in the JVM specification).
    /// </summary>
    /// <param name="reader"></param>
    /// <returns></returns>
    /// <exception cref="MalformedAttributeException">There is no byte left.</exception>
    public static byte ReadU1(ref ClassFormatReader reader) => reader.TryReadU1(out var value) ? value : throw CreateEndException();

    /// <summary>
    /// Reads a number of two bytes from the attribute (u2 in the JVM specification).
    /// </summary>
    /// <param name="reader"></param>
    /// <returns></returns>
    /// <exception cref="MalformedAttributeException">There are no two bytes left.</exception>
    public static ushort ReadU2(ref ClassFormatReader reader) => reader.TryReadU2(out var value) ? value : throw CreateEndException();

    /// <summary>
    /// Creates the exception for an attribute that is too short.
    /// </summary>
    /// <returns></returns>
    static MalformedAttributeException CreateEndException() => CreateFormatException("access beyond the end of attribute");

    /// <summary>
    /// Creates the exception for an attribute whose length is wrong.
    /// </summary>
    /// <param name="message"></param>
    /// <returns></returns>
    public static MalformedAttributeException CreateFormatException(string message) => new($"StackMapTable format error: {message}");

    /// <summary>
    /// Creates the exception for a frame that can't be read.
    /// </summary>
    /// <param name="offset">The bytecode offset of the frame.</param>
    /// <param name="message"></param>
    /// <param name="isOutdated">Whether the frame can be read, but doesn't fit the code.</param>
    /// <returns></returns>
    public static MalformedAttributeException CreateFormatException(BytecodeOffset offset, string message, bool isOutdated = false) => new(offset, $"StackMapTable format error: {message}", isOutdated);

}
