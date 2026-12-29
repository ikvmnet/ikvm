namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Stands for a .NET field: only a name.
/// </summary>
/// <param name="Name"></param>
readonly record struct FakeClrField(string Name);
