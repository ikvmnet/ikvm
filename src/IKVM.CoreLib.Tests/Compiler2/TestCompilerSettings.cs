using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// What a test wants to have different from the defaults.
/// </summary>
sealed record class TestCompilerSettings
{

    /// <summary>
    /// Gets what the user has decided about the code.
    /// </summary>
    public CompilerOptions Options { get; init; } = new();

    /// <summary>
    /// Gets how the class file is read.
    /// </summary>
    public ClassFileParseOptions ParseOptions { get; init; }

    /// <summary>
    /// Gets whether the JIT computes with more precision than the types have, as that of .NET Framework.
    /// </summary>
    public bool UsesExtendedPrecision { get; init; }

    /// <summary>
    /// Gets whether the JIT makes a tail call in spite of a nop between the call and ret, as that of .NET Framework.
    /// </summary>
    public bool IgnoresNopBeforeReturn { get; init; }

    /// <summary>
    /// Gets whether a dynamic call site only creates an object, as the runtime does it for most lambda expressions.
    /// </summary>
    public bool CreatesLambdas { get; init; }

    /// <summary>
    /// Gets the class that lends the current class its access rights, or <c>null</c> if it has its own.
    /// </summary>
    public TestJavaType? HostClass { get; init; }

    /// <summary>
    /// Gets why the class loaders of two classes don't agree about the types in the signature of a method, or <c>null</c> if they do.
    /// </summary>
    public string? LoaderConstraintViolation { get; init; }

    /// <summary>
    /// Gets the methods that are called instead of others with the same class, name and signature.
    /// </summary>
    public TestJavaMethod[]? ReplacedMethods { get; init; }

}
