namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// An instruction that several control flow paths can lead to. What is known there about the local variables and the operand stack,
/// whichever path was taken, comes from <see cref="MethodAnalysis{TJvmType}"/>: the class file declares these types in a stack map frame
/// (JVMS 4.7.4), or the analyzer infers them (JVMS 4.10.2.2).
/// </summary>
/// <param name="Number">The number of the merge point. They are numbered in the order of the code, beginning with 1.</param>
/// <param name="InstructionIndex">The index of the instruction.</param>
/// <param name="FirstValueIndex">The index of the first of its values among those of all merge points.</param>
/// <param name="LocalCount">The number of local variables from the first one to the last one that can be used here. Their values come first.</param>
/// <param name="StackCount">
/// The number of values on the operand stack. They follow those of the local variables, beginning with the bottom of the stack.
/// </param>
/// <param name="IsDeclared">Whether the class file declares the types.</param>
/// <param name="HasUnusableStackValue">
/// Whether the class file declares a value on the operand stack as top, because its type depends on the path. No instruction can use it then.
/// </param>
readonly record struct MergePoint(int Number, int InstructionIndex, int FirstValueIndex, int LocalCount, int StackCount, bool IsDeclared, bool HasUnusableStackValue)
{

    /// <summary>
    /// The number that stands for no merge point.
    /// </summary>
    public const int None = 0;

}
