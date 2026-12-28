namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.Integer.
/// </summary>
[JavaName("java.lang.Integer")]
public class Integer
{

    int _value;

    /// <summary>
    /// Creates an object for a number.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static Integer valueOf(int value) => new() { _value = value };

    /// <summary>
    /// Gets the number.
    /// </summary>
    /// <returns></returns>
    public int intValue() => _value;

}
