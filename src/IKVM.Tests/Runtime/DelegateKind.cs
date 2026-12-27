namespace IKVM.Tests.Runtime;

/// <summary>
/// The kinds of delegate types that Java code can create. The runtime implements the constructor of each differently.
/// </summary>
public enum DelegateKind
{

    /// <summary>
    /// A .NET delegate type.
    /// </summary>
    DotNet,

    /// <summary>
    /// A delegate type that is written in Java and comes from an assembly compiled with ikvmc.
    /// </summary>
    JavaCompiled,

    /// <summary>
    /// A delegate type that is written in Java and defined by a class loader at run time.
    /// </summary>
    JavaDynamic,

}
