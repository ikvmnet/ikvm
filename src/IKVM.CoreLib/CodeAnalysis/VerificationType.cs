namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The type of a value in a local variable or on the operand stack, as the verifier knows it (JVMS 4.10.1.2). Fields, parameters and
/// results have such a type, too.
/// </summary>
/// <remarks>
/// It holds nothing but the type of the type system, which also has types for the null reference and for the values that only the verifier
/// knows. This is no record, and two of them can't be compared with an operator, because only the type system knows whether they are the
/// same: see <see cref="VerificationTypeSystem{TJvmVerifierSystem, TJvmType}"/>. The type with the same name in IKVM.CoreLib.Verification belongs
/// to MethodVerifier, which the existing compiler uses.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly struct VerificationType<TJvmType>
    where TJvmType : notnull
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="type"></param>
    public VerificationType(TJvmType? type)
    {
        Type = type;
    }

    /// <summary>
    /// Gets the type of a value that no instruction can use. This is the default.
    /// </summary>
    public static VerificationType<TJvmType> Top => default;

    /// <summary>
    /// Gets the type in the type system. There is none for <see cref="Top"/>.
    /// </summary>
    public TJvmType? Type { get; }

    /// <inheritdoc />
    public override string ToString() => Type?.ToString() ?? "top";

}
