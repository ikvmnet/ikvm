namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// A local variable in the listing of a <see cref="ListingGenerator"/>.
/// </summary>
/// <param name="Number"></param>
readonly record struct FakeLocal(int Number);
