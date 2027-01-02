namespace IKVM.Tests.Runtime;

/// <summary>
/// A type that classes of Java are forwarded to.
/// </summary>
public class ClassForwardingTarget
{

    /// <summary>
    /// A nested type, whose name .NET writes in another way than Java.
    /// </summary>
    public class Nested
    {

    }

    /// <summary>
    /// Is only here so that a class of Java can call it.
    /// </summary>
    /// <returns></returns>
    public static string Greet() => "hello from .NET";

}
