namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The kinds of types that the verifier distinguishes. Most of them are verification types of the JVM specification (JVMS 4.10.1.2).
/// </summary>
/// <remarks>
/// The order matters: int and the smaller types stand together, and so do the numbers and the references. Whatever can be in a CIL variable is
/// between <see cref="Int"/> and <see cref="Object"/>.
/// </remarks>
enum JvmTypeKind : byte
{

    /// <summary>
    /// There is no type, because nothing is known about a value, or because there is no value.
    /// </summary>
    Top,

    /// <summary>
    /// An int.
    /// </summary>
    Int,

    /// <summary>
    /// A boolean. For the JVM specification such a value is an int. As the type of a value on the operand stack this says that it is 0 or 1.
    /// </summary>
    Boolean,

    /// <summary>
    /// A byte. Only fields, parameters and results have this type, their values are ints.
    /// </summary>
    Byte,

    /// <summary>
    /// A char. Only fields, parameters and results have this type, their values are ints.
    /// </summary>
    Char,

    /// <summary>
    /// A short. Only fields, parameters and results have this type, their values are ints.
    /// </summary>
    Short,

    /// <summary>
    /// A float.
    /// </summary>
    Float,

    /// <summary>
    /// A long.
    /// </summary>
    Long,

    /// <summary>
    /// A double.
    /// </summary>
    Double,

    /// <summary>
    /// The null reference.
    /// </summary>
    Null,

    /// <summary>
    /// An object of a class or an interface, or an array. Its class need not be loadable.
    /// </summary>
    Object,

    /// <summary>
    /// An object that an instruction new has created, before a constructor has been called on it.
    /// </summary>
    Uninitialized,

    /// <summary>
    /// The object that a constructor is executed on, before it has called another constructor.
    /// </summary>
    UninitializedThis,

    /// <summary>
    /// What jsr pushes for ret: the instruction to go on with. Only class files before Java 7 have such values (JVMS 4.10.2.5).
    /// </summary>
    ReturnAddress,

    /// <summary>
    /// The result of a method that returns nothing. No value has this type.
    /// </summary>
    Void,

}
