namespace IKVM.Runtime.Compiler2;

/// <summary>
/// Stands for a Java type. For the compiler it is opaque: only the runtime looks into it.
/// </summary>
/// <param name="JavaType"></param>
readonly record struct RuntimeJvmType(RuntimeJavaType JavaType)
{

    /// <summary>
    /// The type in the type system of the runtime, or null if the handle is nil.
    /// </summary>
    public readonly RuntimeJavaType JavaType = JavaType;

}
