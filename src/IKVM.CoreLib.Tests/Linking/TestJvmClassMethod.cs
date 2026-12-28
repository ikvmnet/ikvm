using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Linking;

/// <summary>
/// Stands for a method in a class file. For the compiler it is opaque: only <see cref="TestJvmTypeSystem"/> looks into it.
/// </summary>
/// <remarks>
/// It isn't a record, because IKVM.Tests also contains this file and can't compile one for .NET Framework.
/// </remarks>
/// <param name="method"></param>
readonly struct TestJvmClassMethod(Method<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod> method)
{

    /// <summary>
    /// Gets the method in the class file.
    /// </summary>
    public Method<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod> Method { get; } = method;

}
