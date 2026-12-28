namespace IKVM.Runtime.Compiler2;

/// <summary>
/// Stands for a method of the class that is being compiled. For the compiler it is opaque: only <see cref="RuntimeMethodCompilerContext"/> looks
/// into it.
/// </summary>
/// <param name="Method">The method in the class file, with its code.</param>
/// <param name="JavaMethod">The method in the type system.</param>
readonly record struct RuntimeJvmClassMethod(Method Method, RuntimeJavaMethod JavaMethod);
