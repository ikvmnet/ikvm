namespace IKVM.Tests.Java.sun.reflect.annotation;

/// <summary>
/// The ways a Java class gets into the runtime. Each keeps the annotations of the class in a different form.
/// </summary>
public enum ClassOrigin
{

    /// <summary>
    /// The class is defined by a class loader at run time.
    /// </summary>
    ClassLoader,

    /// <summary>
    /// The class comes from an assembly that was compiled with ikvmc.
    /// </summary>
    Importer,

}
