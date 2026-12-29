namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// An interface that only its package can use.
/// </summary>
[JavaName("other.HiddenSpeaker")]
[JavaFlags]
public interface HiddenSpeaker
{

    /// <summary>
    /// Says something.
    /// </summary>
    void speak();

}
