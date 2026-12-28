using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Linking;

/// <summary>
/// Stands for a class file. For the compiler it is opaque: only <see cref="TestJvmTypeSystem"/> looks into it.
/// </summary>
/// <remarks>
/// It isn't a record, because IKVM.Tests also contains this file and can't compile one for .NET Framework.
/// </remarks>
/// <param name="classFile"></param>
readonly struct TestJvmClass(ClassFile<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod> classFile)
{

    /// <summary>
    /// Gets the class file.
    /// </summary>
    public ClassFile<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod> ClassFile { get; } = classFile;

}
