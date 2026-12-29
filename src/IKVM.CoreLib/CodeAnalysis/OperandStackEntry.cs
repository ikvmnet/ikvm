namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// A value on the operand stack. Because it knows the value below it, it also stands for the whole stack from there down.
/// </summary>
/// <remarks>
/// All values of a method are in one list, and none of them ever changes. So a stack is just the number of its topmost value, and the stack before
/// each instruction can still be looked at when the whole method has been verified.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly struct OperandStackEntry<TJvmType>
    where TJvmType : notnull
{

    /// <summary>
    /// The <see cref="Producer"/> of a value that is already on the stack at a merge point.
    /// </summary>
    public const int UnknownProducer = -1;

    /// <summary>
    /// What is known about the value.
    /// </summary>
    public readonly VerificationType<TJvmType> Type;

    /// <summary>
    /// The index of the instruction that has pushed the value, or <see cref="UnknownProducer"/> if there can be several. If new has created an
    /// object, it is the call of the constructor as soon as that has happened.
    /// </summary>
    public readonly int Producer;

    /// <summary>
    /// The number of the value below, or 0 if there is none.
    /// </summary>
    public readonly int Below;

    /// <summary>
    /// The number of values from this one down.
    /// </summary>
    public readonly ushort Count;

    /// <summary>
    /// The depth of the stack as the JVM specification counts it, to which a long or a double contributes two units (JVMS 2.6.2).
    /// </summary>
    public readonly ushort Depth;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="producer"></param>
    /// <param name="below"></param>
    /// <param name="count"></param>
    /// <param name="depth"></param>
    public OperandStackEntry(in VerificationType<TJvmType> type, int producer, int below, int count, int depth)
    {
        Type = type;
        Producer = producer;
        Below = below;
        Count = (ushort)count;
        Depth = (ushort)depth;
    }

}
