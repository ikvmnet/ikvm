namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.Long.
/// </summary>
[JavaName("java.lang.Long")]
public class Long
{

    long _value;

    /// <summary>
    /// Creates an object for a number.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static Long valueOf(long value) => new() { _value = value };

    /// <summary>
    /// Gets the number.
    /// </summary>
    /// <returns></returns>
    public long longValue() => _value;

}
