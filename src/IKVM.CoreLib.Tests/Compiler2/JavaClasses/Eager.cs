namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A class with a static initializer that others can see.
/// </summary>
public class Eager
{

    /// <summary>
    /// Says that the class is being initialized.
    /// </summary>
    static Eager() => Lib.say("Eager");

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public Eager()
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="value"></param>
    public Eager(int value)
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="value"></param>
    public Eager(double value)
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="value"></param>
    public Eager(object value)
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="value"></param>
    public Eager(string value)
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    public Eager(int first, int second)
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="third"></param>
    public Eager(string first, long second, float third)
    {

    }

}
