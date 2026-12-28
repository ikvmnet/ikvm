namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.Byte.
/// </summary>
[JavaName("java.lang.Byte")]
public class Byte
{

    byte _value;

    /// <summary>
    /// Creates an object for a byte.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static Byte valueOf(byte value) => new() { _value = value };

    /// <summary>
    /// Gets the value.
    /// </summary>
    /// <returns></returns>
    public byte byteValue() => _value;

}
