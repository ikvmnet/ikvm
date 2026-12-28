namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// The superclass of <see cref="B"/> and <see cref="C"/>.
/// </summary>
public class A
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public A()
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="value"></param>
    public A(int value)
    {

    }

    /// <summary>
    /// Does something with the object.
    /// </summary>
    public virtual void draw() => Lib.say(GetType().Name);

}
