namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.Character.
/// </summary>
[JavaName("java.lang.Character")]
public class Character
{

    char _value;

    /// <summary>
    /// Creates an object for a char.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static Character valueOf(char value) => new() { _value = value };

    /// <summary>
    /// Gets the value.
    /// </summary>
    /// <returns></returns>
    public char charValue() => _value;

}
