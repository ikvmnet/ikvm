using System;

using IKVM.Runtime;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Turns the second compiler on for the classes that are defined until it is disposed of.
/// </summary>
sealed class UseCompiler2 : IDisposable
{

    readonly bool before = JVM.UseCompiler2;

    public UseCompiler2() => JVM.UseCompiler2 = true;

    public void Dispose() => JVM.UseCompiler2 = before;

}
