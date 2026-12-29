using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// What <see cref="FakeTables"/> knows about a type.
/// </summary>
/// <param name="Name">The name, or for an array its descriptor with dots.</param>
/// <param name="Kind"></param>
/// <param name="Superclass">The superclass, or <c>null</c> if there is none.</param>
/// <param name="ComponentType">The type of the components, or <c>null</c> if the type is no array.</param>
/// <param name="IsUnloadable">Whether nothing but the name is known, because the class can't be loaded.</param>
/// <param name="IsHidden">Whether other packages can't use the class. The current class isn't in its package.</param>
readonly record struct FakeTypeRow(string Name, JvmTypeKind Kind, FakeType? Superclass = null, FakeType? ComponentType = null, bool IsUnloadable = false, bool IsHidden = false);
