namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Stands for a .NET method or constructor: only a name.
/// </summary>
/// <param name="Name"></param>
readonly record struct FakeClrMethod(string Name);
