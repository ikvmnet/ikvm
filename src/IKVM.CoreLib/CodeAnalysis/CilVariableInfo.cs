namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What the analyzer has found out about a CIL variable.
/// </summary>
/// <param name="Origin">What its values are in the Java code.</param>
/// <param name="Type">The type that all of its values have.</param>
/// <param name="ArgumentIndex">
/// The index of the argument that has its first value, if the variable is a parameter and all of its values fit into the argument. Otherwise it is
/// <see cref="NoArgument"/>. They don't fit if the code also stores others, such as an int into a short.
/// </param>
/// <param name="VariableToClear">
/// The variable that still holds the last object, if the Java code stores null in this one and no instruction loads it. It gets the null instead, so
/// that the garbage collector can free the object. It is <see cref="CilVariable.None"/> if there is none.
/// </param>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly record struct CilVariableInfo<TJvmType>(VariableOrigin Origin, VerificationType<TJvmType> Type, int ArgumentIndex, CilVariable VariableToClear)
    where TJvmType : notnull
{

    /// <summary>
    /// The <see cref="ArgumentIndex"/> of a variable that needs a place of its own.
    /// </summary>
    public const int NoArgument = -1;

}
