using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Stands for a field that Java code accesses. For the compiler it is opaque: only <see cref="TestMethodCompilerContext"/> looks into it.
/// </summary>
/// <param name="JavaField"></param>
readonly record struct TestJvmField(TestJavaField JavaField);
