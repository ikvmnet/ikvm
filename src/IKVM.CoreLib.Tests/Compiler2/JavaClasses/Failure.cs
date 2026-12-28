namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// The exception that <see cref="Lib.fail"/> throws.
/// </summary>
public class Failure : JavaRuntimeException
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public Failure()
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="shape"></param>
    public Failure(Shape shape) : base(shape.ToString())
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="message"></param>
    public Failure(string message) : base(message)
    {

    }

}
