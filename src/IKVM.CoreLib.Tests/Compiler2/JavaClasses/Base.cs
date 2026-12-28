using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A class in another package than all others.
/// </summary>
[JavaName("other.Base")]
public class Base : Root, Shape
{

    /// <summary>
    /// A field that everybody can use.
    /// </summary>
    public int size;

    /// <summary>
    /// A field that only subclasses can use.
    /// </summary>
    [JavaFlags(ClassFileAccessFlags.Protected)]
    public int secret;

    /// <summary>
    /// A field that only the package can use.
    /// </summary>
    [JavaFlags]
    public int hidden;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    [JavaFlags(ClassFileAccessFlags.Protected)]
    public Base()
    {

    }

    /// <summary>
    /// A method that only subclasses can use.
    /// </summary>
    [JavaFlags(ClassFileAccessFlags.Protected)]
    public void open() => Lib.say("open");

    /// <inheritdoc />
    public void draw() => Lib.say("Base");

    /// <inheritdoc />
    public void move(int x, int y) => Lib.say($"Base {x} {y}");

    /// <summary>
    /// A method that only the package can use.
    /// </summary>
    [JavaFlags]
    public void hide() => Lib.say("hide");

}
