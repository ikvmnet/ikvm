namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Stands for a field: the number of its row in <see cref="FakeTables"/>.
/// </summary>
/// <param name="Row"></param>
readonly record struct FakeField(int Row);
