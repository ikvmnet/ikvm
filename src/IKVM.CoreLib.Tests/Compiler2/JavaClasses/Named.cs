namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// An interface that <see cref="Derived"/> implements itself. It also has a private method, which is <see cref="RuntimeMethods.secret"/>.
/// </summary>
public interface Named
{

    /// <summary>
    /// Does something with the object.
    /// </summary>
    void name();

}
