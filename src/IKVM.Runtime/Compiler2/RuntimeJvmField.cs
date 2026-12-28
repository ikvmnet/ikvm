namespace IKVM.Runtime.Compiler2;

/// <summary>
/// Stands for a field that Java code accesses. For the compiler it is opaque: only <see cref="RuntimeMethodCompilerContext"/> looks into it.
/// </summary>
/// <param name="JavaField"></param>
readonly record struct RuntimeJvmField(RuntimeJavaField JavaField)
{

    /// <summary>
    /// The field in the type system of the runtime.
    /// </summary>
    public readonly RuntimeJavaField JavaField = JavaField;

}
