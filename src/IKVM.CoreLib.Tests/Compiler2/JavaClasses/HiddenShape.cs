namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A class that only its package can use, although other packages can get objects of it.
/// </summary>
[JavaName("other.HiddenShape")]
[JavaFlags]
public class HiddenShape;
