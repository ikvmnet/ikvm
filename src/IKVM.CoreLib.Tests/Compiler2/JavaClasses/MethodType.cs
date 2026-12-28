using System;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Stands for java.lang.invoke.MethodType.
/// </summary>
/// <param name="delegateType"></param>
[JavaName("java.lang.invoke.MethodType")]
public class MethodType(Type? delegateType)
{

    /// <summary>
    /// Gets the delegate type with the same parameters and the same result, or <c>null</c> if it has a class that couldn't be loaded.
    /// </summary>
    public Type? DelegateType { get; } = delegateType;

}
