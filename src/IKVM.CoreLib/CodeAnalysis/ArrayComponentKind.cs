namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The kinds of values that the components of an array can have. The primitive types have the codes that newarray uses for them
/// (JVMS 6.5).
/// </summary>
enum ArrayComponentKind : byte
{

    /// <summary>
    /// The type is not an array.
    /// </summary>
    None = 0,

    /// <summary>
    /// The components are of type boolean.
    /// </summary>
    Boolean = 4,

    /// <summary>
    /// The components are of type char.
    /// </summary>
    Char = 5,

    /// <summary>
    /// The components are of type float.
    /// </summary>
    Float = 6,

    /// <summary>
    /// The components are of type double.
    /// </summary>
    Double = 7,

    /// <summary>
    /// The components are of type byte.
    /// </summary>
    Byte = 8,

    /// <summary>
    /// The components are of type short.
    /// </summary>
    Short = 9,

    /// <summary>
    /// The components are of type int.
    /// </summary>
    Int = 10,

    /// <summary>
    /// The components are of type long.
    /// </summary>
    Long = 11,

    /// <summary>
    /// The components are objects or arrays.
    /// </summary>
    Reference = 12,

}
