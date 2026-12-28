using System;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.Exception.
/// </summary>
public class JavaException : Exception
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public JavaException()
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="message"></param>
    public JavaException(string message) : base(message)
    {

    }

}
