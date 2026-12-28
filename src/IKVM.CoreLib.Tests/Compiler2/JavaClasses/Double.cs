namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.Double.
/// </summary>
[JavaName("java.lang.Double")]
public class Double
{

    double _value;

    /// <summary>
    /// Creates an object for a double.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static Double valueOf(double value) => new() { _value = value };

    /// <summary>
    /// Gets the value.
    /// </summary>
    /// <returns></returns>
    public double doubleValue() => _value;

}
