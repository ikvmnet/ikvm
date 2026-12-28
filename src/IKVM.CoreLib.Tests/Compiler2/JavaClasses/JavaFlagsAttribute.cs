using System;

using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Gives a class or a member other access flags in Java. All of them are public in .NET, so that compiled methods can use them.
/// </summary>
/// <param name="flags">Without any flag only the package can use it.</param>
[AttributeUsage(AttributeTargets.All, Inherited = false)]
sealed class JavaFlagsAttribute(ClassFileAccessFlags flags = 0) : Attribute
{

    /// <summary>
    /// Gets the flags. They don't contain those that .NET knows as well, such as static.
    /// </summary>
    public ClassFileAccessFlags Flags { get; } = flags;

}
