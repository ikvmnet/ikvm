namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// An interface.
/// </summary>
public interface Shape
{

    /// <summary>
    /// Does something with the object.
    /// </summary>
    void draw();

    /// <summary>
    /// Does something with the object and two numbers.
    /// </summary>
    /// <param name="x"></param>
    /// <param name="y"></param>
    void move(int x, int y);

}
