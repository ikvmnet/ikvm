namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// One of two classes that have a superclass and an interface in common.
/// </summary>
public class B : A, Shape
{

    /// <inheritdoc />
    public void move(int x, int y) => Lib.say($"B {x} {y}");

}
