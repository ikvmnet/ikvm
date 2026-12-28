namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.IllegalAccessException.
/// </summary>
/// <param name="message"></param>
[JavaName("java.lang.IllegalAccessException")]
public class IllegalAccessException(string message) : JavaException
{

    /// <inheritdoc />
    public override string Message { get; } = message;

}
