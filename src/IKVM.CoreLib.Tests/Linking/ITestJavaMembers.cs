namespace IKVM.CoreLib.Tests.Linking;

/// <summary>
/// Knows the fields and methods of the types that <see cref="TestJvmTypeSystem"/> links against.
/// </summary>
interface ITestJavaMembers
{

    /// <summary>
    /// Finds a field of a type or of one of its base types.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <param name="signature"></param>
    /// <returns><c>null</c> if there is none.</returns>
    TestJavaField? GetField(TestJavaType type, string name, string signature);

    /// <summary>
    /// Finds a method of a type.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <param name="signature"></param>
    /// <param name="inherit">Whether the base types are also searched.</param>
    /// <returns><c>null</c> if there is none.</returns>
    TestJavaMethod? GetMethod(TestJavaType type, string name, string signature, bool inherit);

}
