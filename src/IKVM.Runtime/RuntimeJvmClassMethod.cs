namespace IKVM.Runtime;

/// <summary>
/// Stands for a method in a class file. For the compiler it is opaque: only <see cref="RuntimeJvmTypeSystem"/> looks into it.
/// </summary>
/// <param name="Method"></param>
readonly record struct RuntimeJvmClassMethod(Method Method);
