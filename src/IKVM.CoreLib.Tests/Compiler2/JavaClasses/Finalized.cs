namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A class whose objects have a finalizer.
/// </summary>
public class Finalized
{

    /// <summary>
    /// A field.
    /// </summary>
    public int count;

    /// <summary>
    /// Stands for java.lang.Object.finalize.
    /// </summary>
    public void finalize()
    {

    }

}
