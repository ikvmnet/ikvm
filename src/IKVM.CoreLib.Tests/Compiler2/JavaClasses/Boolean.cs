namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.Boolean.
/// </summary>
[JavaName("java.lang.Boolean")]
public class Boolean
{

    bool _value;

    /// <summary>
    /// Creates an object for a value of type boolean.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static Boolean valueOf(bool value) => new() { _value = value };

    /// <summary>
    /// Gets the value.
    /// </summary>
    /// <returns></returns>
    public bool booleanValue() => _value;

}
