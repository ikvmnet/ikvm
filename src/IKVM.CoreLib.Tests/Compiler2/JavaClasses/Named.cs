using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// An interface that <see cref="Derived"/> implements itself.
/// </summary>
public interface Named
{

    /// <summary>
    /// Does something with the object.
    /// </summary>
    void name();

    /// <summary>
    /// A method that only the interface can use.
    /// </summary>
    [JavaFlags(ClassFileAccessFlags.Private)]
    void secret();

}
