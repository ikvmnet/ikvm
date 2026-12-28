namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.Short.
/// </summary>
[JavaName("java.lang.Short")]
public class Short
{

    short _value;

    /// <summary>
    /// Creates an object for a number.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static Short valueOf(short value) => new() { _value = value };

    /// <summary>
    /// Gets the number.
    /// </summary>
    /// <returns></returns>
    public short shortValue() => _value;

}
