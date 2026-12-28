namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.Float.
/// </summary>
[JavaName("java.lang.Float")]
public class Float
{

    float _value;

    /// <summary>
    /// Creates an object for a float.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static Float valueOf(float value) => new() { _value = value };

    /// <summary>
    /// Gets the value.
    /// </summary>
    /// <returns></returns>
    public float floatValue() => _value;

}
