using System;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.invoke.CallSite.
/// </summary>
/// <param name="target"></param>
[JavaName("java.lang.invoke.CallSite")]
public class CallSite(Delegate? target)
{

    /// <summary>
    /// Gets what the call site calls.
    /// </summary>
    public Delegate? Target { get; } = target;

}
