using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// The class that the methods in the tests belong to.
/// </summary>
public class Subject
{

    /// <summary>
    /// A field.
    /// </summary>
    public int count;

    /// <summary>
    /// A field that only takes the numbers 0 and 1.
    /// </summary>
    public bool flag;

    /// <summary>
    /// A field for objects.
    /// </summary>
    public object? value;

    /// <summary>
    /// A static field.
    /// </summary>
    public static int total;

    /// <summary>
    /// A static field that only takes the numbers 0 and 1.
    /// </summary>
    public static bool isOpen;

    /// <summary>
    /// A volatile field.
    /// </summary>
    public volatile int volatileA;

    /// <summary>
    /// Another volatile field.
    /// </summary>
    public volatile int volatileB;

    /// <summary>
    /// A volatile field for an interface.
    /// </summary>
    public volatile Shape? volatileShape;

    /// <summary>
    /// A volatile static field.
    /// </summary>
    public static volatile int volatileC;

    /// <summary>
    /// A volatile field that .NET can't access with a single instruction.
    /// </summary>
    [JavaFlags(ClassFileAccessFlags.Public | ClassFileAccessFlags.Volatile)]
    public long volatileLong;

    /// <summary>
    /// A field whose value can't change.
    /// </summary>
    [JavaFlags(ClassFileAccessFlags.Final)]
    public int size;

    /// <summary>
    /// A field that no other class can access.
    /// </summary>
    [JavaFlags(ClassFileAccessFlags.Private)]
    public int hidden;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public Subject()
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="value"></param>
    public Subject(int value) => count = value;

    /// <summary>
    /// Returns the value of the field.
    /// </summary>
    /// <returns></returns>
    public int getCount() => count;

    /// <summary>
    /// Sets the value of the field.
    /// </summary>
    /// <param name="value"></param>
    public void setCount(int value) => count = value;

    /// <summary>
    /// Does nothing else than to say that it has been called.
    /// </summary>
    public void close() => Lib.say("close");

    /// <summary>
    /// A method that no other class can call.
    /// </summary>
    [JavaFlags(ClassFileAccessFlags.Private)]
    public void hide() => Lib.say("hide");

}
