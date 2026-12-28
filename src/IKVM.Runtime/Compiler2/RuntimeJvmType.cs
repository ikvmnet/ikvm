namespace IKVM.Runtime.Compiler2;

/// <summary>
/// Stands for a Java type. For the compiler it is opaque: only <see cref="RuntimeMethodCompilerContext"/> looks into it.
/// </summary>
/// <param name="JavaType"></param>
readonly record struct RuntimeJvmType(RuntimeJavaType JavaType);
