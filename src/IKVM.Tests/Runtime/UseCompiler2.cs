using System;

using IKVM.Runtime;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Turns the second compiler on for the classes that are defined until it is disposed of.
/// </summary>
sealed class UseCompiler2 : IDisposable
{

    readonly bool before = JVM.UseCompiler2;

    /// <summary>
    /// Initializes a new instance, and turns the second compiler on.
    /// </summary>
    public UseCompiler2() => JVM.UseCompiler2 = true;

    /// <summary>
    /// Sets everything back to what it was before.
    /// </summary>
    public void Dispose() => JVM.UseCompiler2 = before;

}
