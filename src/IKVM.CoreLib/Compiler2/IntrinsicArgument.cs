using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// What is known about an argument of a call that may be replaced by something better.
/// </summary>
/// <param name="Type"></param>
/// <param name="Producer">
/// The instruction that has pushed the argument, which may be a constant, or <c>null</c> if there can be several.
/// </param>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly record struct IntrinsicArgument<TJvmType>(VerificationType<TJvmType> Type, JvmInstruction? Producer)
    where TJvmType : notnull;
