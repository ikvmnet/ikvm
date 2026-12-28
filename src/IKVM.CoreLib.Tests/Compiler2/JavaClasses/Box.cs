namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A class with a value.
/// </summary>
public class Box
{

    /// <summary>
    /// The value.
    /// </summary>
    public int count;

    /// <summary>
    /// A volatile static field.
    /// </summary>
    public static volatile int volatileA;

    /// <summary>
    /// Another volatile static field.
    /// </summary>
    public static volatile int volatileB;

    /// <summary>
    /// A third volatile static field.
    /// </summary>
    public static volatile int volatileC;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public Box()
    {

    }

    /// <summary>
    /// Initializes a new instance with a value.
    /// </summary>
    /// <param name="count"></param>
    public Box(int count) => this.count = count;

    /// <summary>
    /// Gets the value.
    /// </summary>
    /// <returns></returns>
    public int size() => count;

    /// <summary>
    /// Has a parameter that only takes the numbers 0 and 1.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="value"></param>
    public void set(string name, bool value) => Lib.say(name + value);

}
