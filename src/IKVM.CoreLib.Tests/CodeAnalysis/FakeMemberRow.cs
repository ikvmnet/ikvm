namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// What <see cref="FakeTables"/> knows about a field or a method.
/// </summary>
/// <param name="DeclaringType"></param>
/// <param name="Name"></param>
/// <param name="Type">The type of the field, or of the result of the method.</param>
/// <param name="ParameterTypes">The types of the parameters, without the object of an instance method. A field has none.</param>
readonly record struct FakeMemberRow(FakeType DeclaringType, string Name, FakeType Type, params FakeType[] ParameterTypes);
