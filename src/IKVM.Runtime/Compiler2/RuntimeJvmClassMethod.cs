namespace IKVM.Runtime.Compiler2;

/// <summary>
/// Stands for a method of the class that is being compiled. For the compiler it is opaque: only <see cref="RuntimeMethodCompilerContext"/> looks
/// into it.
/// </summary>
/// <param name="Method"></param>
/// <param name="JavaMethod"></param>
readonly record struct RuntimeJvmClassMethod(Method Method, RuntimeJavaMethod JavaMethod)
{

    /// <summary>
    /// The method in the class file, with its code.
    /// </summary>
    public readonly Method Method = Method;

    /// <summary>
    /// The method in the type system of the runtime.
    /// </summary>
    public readonly RuntimeJavaMethod JavaMethod = JavaMethod;

}
