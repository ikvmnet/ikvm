using System;

namespace IKVM.Tests.Runtime;

/// <summary>
/// A class that is serializable for Java and has a field of a .NET value type.
/// </summary>
public class DateTimeField : java.io.Serializable.__Interface
{

    /// <summary>
    /// For Java this field refers to an object of the class <c>cli.System.DateTime</c>.
    /// </summary>
    public DateTime Value;

}
