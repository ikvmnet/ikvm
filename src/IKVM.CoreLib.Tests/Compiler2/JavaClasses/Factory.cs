namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A class that everybody can use, with methods that work with objects of classes that only its package can use.
/// </summary>
[JavaName("other.Factory")]
public static class Factory
{

    /// <summary>
    /// Creates a circle.
    /// </summary>
    /// <returns></returns>
    public static HiddenCircle createCircle() => new();

    /// <summary>
    /// Creates a square.
    /// </summary>
    /// <returns></returns>
    public static HiddenSquare createSquare() => new();

    /// <summary>
    /// Says of which class an object is.
    /// </summary>
    /// <param name="shape"></param>
    public static void use(HiddenShape shape) => Lib.say(shape.GetType().Name);

    /// <summary>
    /// Lets an object say something.
    /// </summary>
    /// <param name="speaker"></param>
    public static void speak(HiddenSpeaker speaker) => speaker.speak();

}
