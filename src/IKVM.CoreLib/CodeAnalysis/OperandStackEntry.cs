namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// A value on the operand stack.
/// </summary>
/// <param name="Type">What is known about the value.</param>
/// <param name="Producer">
/// The index of the instruction that has pushed the value, or <see cref="UnknownProducer"/> if there can be several. If new has created an
/// object, it is the call of the constructor as soon as that has happened.
/// </param>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly record struct OperandStackEntry<TJvmType>(VerificationType<TJvmType> Type, int Producer)
    where TJvmType : notnull
{

    /// <summary>
    /// The <see cref="Producer"/> of a value that is already on the stack at a merge point.
    /// </summary>
    public const int UnknownProducer = -1;

}
