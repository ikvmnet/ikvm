namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Stands for a method that the code calls: the number of its row in <see cref="FakeTables"/>.
/// </summary>
/// <param name="Row"></param>
readonly record struct FakeMethod(int Row);
