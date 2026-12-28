namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A class whose superclass is in another package.
/// </summary>
public class Derived : Base, Named
{

    /// <inheritdoc />
    public void name() => Lib.say("Derived");

    /// <inheritdoc />
    public void secret() => Lib.say("secret");

}
