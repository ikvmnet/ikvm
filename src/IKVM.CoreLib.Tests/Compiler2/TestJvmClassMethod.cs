using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// A method of the class that is being compiled, in the class file and in the type system.
/// </summary>
/// <param name="Method">The method in the class file, with its code.</param>
/// <param name="JavaMethod">The method in the type system.</param>
sealed record class TestJvmClassMethod(Method<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod> Method, TestJavaMethod JavaMethod);
