namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Stands for a type: the number of its row in <see cref="FakeTables"/>, or 0 for no type. There is no object behind it.
/// </summary>
/// <param name="Row"></param>
readonly record struct FakeType(int Row);
