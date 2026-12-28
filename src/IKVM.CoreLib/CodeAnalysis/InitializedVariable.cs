namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// A CIL variable in which a new object has to be stored after its constructor has been called.
/// </summary>
/// <param name="ConstructorCall">The index of the instruction that calls the constructor.</param>
/// <param name="Variable"></param>
readonly record struct InitializedVariable(int ConstructorCall, CilVariable Variable);
