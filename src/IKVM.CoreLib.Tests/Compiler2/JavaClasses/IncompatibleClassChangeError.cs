using System;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.IncompatibleClassChangeError.
/// </summary>
[JavaName("java.lang.IncompatibleClassChangeError")]
public class IncompatibleClassChangeError : JavaError
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public IncompatibleClassChangeError()
    {

    }

    /// <summary>
    /// Gets or sets the exception that has caused the error.
    /// </summary>
    internal Exception? Cause { get; set; }

}
