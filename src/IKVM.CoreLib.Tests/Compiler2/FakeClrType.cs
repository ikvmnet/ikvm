namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Stands for a .NET type: only a name, without a type behind it.
/// </summary>
/// <param name="Name"></param>
readonly record struct FakeClrType(string Name);
