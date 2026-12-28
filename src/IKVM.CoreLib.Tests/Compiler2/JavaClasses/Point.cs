namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A value type of .NET. Java code works with it as an object.
/// </summary>
public struct Point
{

    /// <summary>
    /// The only coordinate.
    /// </summary>
    public int x;

    /// <summary>
    /// Gets the coordinate.
    /// </summary>
    /// <returns></returns>
    public int getX() => x;

    /// <summary>
    /// Adds a number to the coordinate.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public int plus(int value) => x + value;

}
