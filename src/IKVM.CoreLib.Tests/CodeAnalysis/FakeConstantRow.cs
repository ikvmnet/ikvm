using IKVM.ByteCode;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// What <see cref="FakeTables"/> knows about a constant.
/// </summary>
/// <param name="Kind"></param>
/// <param name="Type">The class that the constant names, or the one that its field or method belongs to.</param>
/// <param name="Member">The number of the row of the field or the method, if the constant names one.</param>
readonly record struct FakeConstantRow(ConstantKind Kind, FakeType Type, int Member = 0);
