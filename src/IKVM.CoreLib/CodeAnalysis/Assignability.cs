namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Whether a value of one type can be used where another type is expected (isAssignable in JVMS 4.10.1.2).
/// </summary>
enum Assignability : byte
{

    /// <summary>
    /// The analyzer has to refuse it.
    /// </summary>
    NotAssignable,

    /// <summary>
    /// The analyzer accepts it without knowing that the value has the expected type. See
    /// <see cref="VerificationTypeSystem{TJvmVerifierSystem, TJvmType}.IsUnchecked"/>.
    /// </summary>
    Unchecked,

    /// <summary>
    /// Every value of the first type is a value of the other one.
    /// </summary>
    Assignable,

}
