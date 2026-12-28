using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Stands for a Java type. For the compiler it is opaque: only <see cref="TestMethodCompilerContext"/> looks into it.
/// </summary>
/// <param name="JavaType"></param>
readonly record struct TestJvmType(TestJavaType JavaType)
{

    /// <inheritdoc />
    public override string ToString() => JavaType?.ToString() ?? "";

}
