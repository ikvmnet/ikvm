namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.invoke.MethodHandles.
/// </summary>
[JavaName("java.lang.invoke.MethodHandles")]
public static class MethodHandles
{

    /// <summary>
    /// Creates a lookup object for the caller.
    /// </summary>
    /// <param name="callerID">What identifies the caller. Java code doesn't know this parameter, the compiler passes it.</param>
    /// <returns></returns>
    public static Lookup lookup(object callerID) => new();

}
