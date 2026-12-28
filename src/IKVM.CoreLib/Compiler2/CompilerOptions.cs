namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// What the user has decided about the code of a class.
/// </summary>
sealed record class CompilerOptions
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
    /// Gets whether classes that can't be loaded now are looked for again when the code is executed. Otherwise what needs one of them throws a
    /// NoClassDefFoundError.
    /// </summary>
    public bool BindsDynamically { get; init; } = true;

    /// <summary>
    /// Gets whether only an initializer may store into a final field. For a long time no JVM looked at that.
    /// </summary>
    public bool ChecksFinalStores { get; init; }

}
