namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// An operand that the verifier accepts for an instruction, although it may not have the type that the instruction expects. Whoever
/// executes the instruction has to convert it before: to the class with a cast that can fail, or from an int to a boolean, of which only
/// the lowest bit counts (JVMS 6.5, bastore and putfield).
/// </summary>
/// <param name="StackIndex">How many other operands are above it on the stack.</param>
/// <param name="Type">The expected type.</param>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly record struct OperandConversion<TJvmType>(int StackIndex, VerificationType<TJvmType> Type)
    where TJvmType : notnull;
