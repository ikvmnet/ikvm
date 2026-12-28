using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Stands for a method that Java code calls. For the compiler it is opaque: only <see cref="TestMethodCompilerContext"/> looks into it.
/// </summary>
/// <param name="JavaMethod"></param>
readonly record struct TestJvmMethod(TestJavaMethod JavaMethod);
