using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Stands for a method of the class that is being compiled. For the compiler it is opaque: only <see cref="TestMethodCompilerContext"/> looks into
/// it.
/// </summary>
/// <param name="Method">The method in the class file, with its code.</param>
/// <param name="JavaMethod">The method in the type system.</param>
readonly record struct TestJvmClassMethod(Method<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod> Method, TestJavaMethod JavaMethod);
