namespace IKVM.Runtime.Compiler2;

/// <summary>
/// Stands for a field that Java code accesses. For the compiler it is opaque: only <see cref="RuntimeMethodCompilerContext"/> looks into it.
/// </summary>
/// <param name="JavaField"></param>
readonly record struct RuntimeJvmField(RuntimeJavaField JavaField);
