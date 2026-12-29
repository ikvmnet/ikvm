using System;

using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// What a test wants to have different from the defaults.
/// </summary>
sealed record class TestCompilerSettings
{

    /// <summary>
    /// Gets whether the code gets debugging symbols.
    /// </summary>
    public bool EmitsSymbols { get; init; }

    /// <summary>
    /// Gets whether the code gets line numbers for stack traces.
    /// </summary>
    public bool EmitsStackTraceInfo { get; init; }

    /// <summary>
    /// Gets whether classes that can't be loaded now are looked for again when the code is executed.
    /// </summary>
    public bool BindsDynamically { get; init; } = true;

    /// <summary>
    /// Gets whether only an initializer may store into a final field.
    /// </summary>
    public bool ChecksFinalStores { get; init; }

    /// <summary>
    /// Gets how the class file is read.
    /// </summary>
    public ClassFileParseOptions ParseOptions { get; init; }

    /// <summary>
    /// Gets whether the JIT optimizes the methods at once. Otherwise .NET only does so when they have been called often enough.
    /// </summary>
    public bool IsOptimized { get; init; }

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
    /// Gets the exception that is thrown when an intrinsic has to be written, or <c>null</c> if there is no mistake in what the compiler is told.
    /// </summary>
    public Exception? IntrinsicMistake { get; init; }

    /// <summary>
    /// Gets the class that lends the current class its access rights, or <c>null</c> if it has its own.
    /// </summary>
    public TestJavaType? HostClass { get; init; }

    /// <summary>
    /// Gets whether the classes of other packages are in the same .NET assembly as the current class.
    /// </summary>
    public bool HasOneAssembly { get; init; }

    /// <summary>
    /// Gets why the class loaders of two classes don't agree about the types in the signature of a method, or <c>null</c> if they do.
    /// </summary>
    public string? LoaderConstraintViolation { get; init; }

    /// <summary>
    /// Gets the name of the methods that .NET can't call directly, or <c>null</c> if there are none.
    /// </summary>
    public string? DynamicOnlyMethod { get; init; }

    /// <summary>
    /// Gets the methods that are called instead of others with the same class, name and signature.
    /// </summary>
    public TestJavaMethod[]? ReplacedMethods { get; init; }

}
