namespace IKVM.Runtime;

/// <summary>
/// The instructions in which a variable of the local variable table is in scope and one local holds it.
/// </summary>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <param name="Name">The name of the variable.</param>
/// <param name="Local">The local that holds the variable.</param>
/// <param name="StartIndex">The index of the first instruction.</param>
/// <param name="EndIndex">The index of the instruction after the last one.</param>
readonly record struct LocalVarRange<TJvmType>(string Name, LocalVar<TJvmType> Local, int StartIndex, int EndIndex)
    where TJvmType : class
{

    /// <summary>
    /// Gets whether the instruction is in the range.
    /// </summary>
    internal bool Contains(int index) => StartIndex <= index && index < EndIndex;

}
