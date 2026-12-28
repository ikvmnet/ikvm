namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A class that implements an interface.
/// </summary>
public class Circle : Shape
{

    /// <inheritdoc />
    public void draw() => Lib.say("Circle");

    /// <inheritdoc />
    public void move(int x, int y) => Lib.say($"Circle {x} {y}");

}
