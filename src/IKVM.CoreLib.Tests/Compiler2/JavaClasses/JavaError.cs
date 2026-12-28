using System;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.Error, and for every error that the compiler lets a method throw.
/// </summary>
public class JavaError : Exception
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public JavaError()
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="message"></param>
    public JavaError(string message) : base(message)
    {

    }

}
