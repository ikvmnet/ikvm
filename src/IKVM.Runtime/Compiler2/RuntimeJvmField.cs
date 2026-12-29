namespace IKVM.Runtime.Compiler2;

/// <summary>
/// Stands for a field that Java code accesses. For the compiler it is opaque: only the runtime looks into it.
/// </summary>
/// <param name="JavaField"></param>
readonly record struct RuntimeJvmField(RuntimeJavaField JavaField)
{

    /// <summary>
    /// The field in the type system of the runtime, or null if the handle is nil.
    /// </summary>
    public readonly RuntimeJavaField JavaField = JavaField;

}
