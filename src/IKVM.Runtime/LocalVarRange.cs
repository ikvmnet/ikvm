namespace IKVM.Runtime;

/// <summary>
/// The instructions in which a variable of the local variable table is in scope and one local holds it.
/// </summary>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly struct LocalVarRange<TJvmType>
    where TJvmType : notnull
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    internal LocalVarRange(string name, LocalVar<TJvmType> local, int startIndex, int endIndex)
    {
        Name = name;
        Local = local;
        StartIndex = startIndex;
        EndIndex = endIndex;
    }

    /// <summary>
    /// Gets the name of the variable.
    /// </summary>
    internal string Name { get; }

    /// <summary>
    /// Gets the local that holds the variable.
    /// </summary>
    internal LocalVar<TJvmType> Local { get; }

    /// <summary>
    /// Gets the index of the first instruction.
    /// </summary>
    internal int StartIndex { get; }

    /// <summary>
    /// Gets the index of the instruction after the last one.
    /// </summary>
    internal int EndIndex { get; }

    /// <summary>
    /// Gets whether the instruction is in the range.
    /// </summary>
    internal bool Contains(int index) => StartIndex <= index && index < EndIndex;

}
