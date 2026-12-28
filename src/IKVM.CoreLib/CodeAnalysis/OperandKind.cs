namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What an instruction needs as an operand, if that doesn't depend on anything but the instruction.
/// </summary>
enum OperandKind : byte
{

    /// <summary>
    /// An int, or one of the smaller types that are ints on the operand stack.
    /// </summary>
    Int,

    /// <summary>
    /// A long.
    /// </summary>
    Long,

    /// <summary>
    /// A float.
    /// </summary>
    Float,

    /// <summary>
    /// A double.
    /// </summary>
    Double,

    /// <summary>
    /// An object or an array, or null. A constructor must have been called on the object.
    /// </summary>
    Object,

    /// <summary>
    /// An array of int, or null.
    /// </summary>
    IntArray,

    /// <summary>
    /// An array of long, or null.
    /// </summary>
    LongArray,

    /// <summary>
    /// An array of float, or null.
    /// </summary>
    FloatArray,

    /// <summary>
    /// An array of double, or null.
    /// </summary>
    DoubleArray,

    /// <summary>
    /// An array of byte or boolean, or null. The same instructions work with both.
    /// </summary>
    ByteOrBooleanArray,

    /// <summary>
    /// An array of char, or null.
    /// </summary>
    CharArray,

    /// <summary>
    /// An array of short, or null.
    /// </summary>
    ShortArray,

    /// <summary>
    /// An array of objects or arrays, or null.
    /// </summary>
    ReferenceArray,

    /// <summary>
    /// An array, whatever its components are, or null.
    /// </summary>
    AnyArray,

}
