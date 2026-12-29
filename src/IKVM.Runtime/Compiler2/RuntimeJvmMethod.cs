namespace IKVM.Runtime.Compiler2;

/// <summary>
/// Stands for a method that Java code calls. For the compiler it is opaque: only the runtime looks into it.
/// </summary>
/// <param name="JavaMethod"></param>
readonly record struct RuntimeJvmMethod(RuntimeJavaMethod JavaMethod)
{

    /// <summary>
    /// The method in the type system of the runtime, or null if the handle is nil.
    /// </summary>
    public readonly RuntimeJavaMethod JavaMethod = JavaMethod;

}
