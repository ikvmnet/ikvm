namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Another subclass that only its package can use.
/// </summary>
[JavaName("other.HiddenSquare")]
[JavaFlags]
public class HiddenSquare : HiddenShape;
