namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// The superclass of <see cref="Base"/>.
/// </summary>
[JavaName("other.Root")]
public class Root
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public Root()
    {

    }

    /// <summary>
    /// A method that everybody can use.
    /// </summary>
    public void show() => Lib.say("show");

}
