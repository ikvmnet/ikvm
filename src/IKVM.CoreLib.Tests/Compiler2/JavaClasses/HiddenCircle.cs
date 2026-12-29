namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A subclass that only its package can use, too.
/// </summary>
[JavaName("other.HiddenCircle")]
[JavaFlags]
public class HiddenCircle : HiddenShape;
