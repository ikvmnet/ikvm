using System;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Gives a class another name in Java. The others have the same as in .NET, and no package.
/// </summary>
/// <param name="name"></param>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Interface | AttributeTargets.Struct, Inherited = false)]
sealed class JavaNameAttribute(string name) : Attribute
{

    /// <summary>
    /// Gets the name with the package.
    /// </summary>
    public string Name { get; } = name;

}
