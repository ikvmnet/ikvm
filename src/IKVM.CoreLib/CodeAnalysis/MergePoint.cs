namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// An instruction that several control flow paths can lead to. What is known there about the local variables and the operand stack,
/// whichever path was taken, comes from <see cref="MethodAnalysis{TJvmType}"/>: the class file declares these types in a stack map frame
/// (JVMS 4.7.4), or the analyzer infers them (JVMS 4.10.2.2).
/// </summary>
sealed class MergePoint
{

    /// <summary>
    /// Gets the position among the merge points of the method, which are in the order of the code.
    /// </summary>
    public int Number { get; private set; }

    /// <summary>
    /// Gets the index of the instruction.
    /// </summary>
    public int InstructionIndex { get; private set; }

    /// <summary>
    /// Gets whether the class file declares the types. Then everything that arrives here has to be assignable to them.
    /// </summary>
    public bool IsDeclared { get; private set; }

    /// <summary>
    /// Gets whether the types are known, because they are declared or because something has arrived here.
    /// </summary>
    public bool HasTypes { get; private set; }

    /// <summary>
    /// Gets the index of the first of its types among those of all merge points.
    /// </summary>
    public int FirstValueIndex { get; private set; }

    /// <summary>
    /// Gets the number of local variables from the first one to the last one that can be used here. Their types come first.
    /// </summary>
    public int LocalCount { get; private set; }

    /// <summary>
    /// Gets the number of values on the operand stack. Their types follow those of the local variables, beginning with the bottom of the stack.
    /// </summary>
    public int StackCount { get; private set; }

    /// <summary>
    /// Gets or sets whether the class file declares a value on the operand stack as top, because its type depends on the path. No instruction can
    /// use it then.
    /// </summary>
    public bool HasUnusableStackValue { get; set; }

    /// <summary>
    /// Gets or sets whether this is a constructor that hasn't called another constructor yet (flagThisUninit in JVMS 4.10.1.4).
    /// </summary>
    public bool IsThisUninitialized { get; set; }

    /// <summary>
    /// Gets or sets whether nothing can ever lead here, because a stack map frame declares an uninitialized "this" in a method that is no
    /// constructor.
    /// </summary>
    public bool IsUnreachable { get; set; }

    /// <summary>
    /// Gets or sets whether the types have changed since the analyzer has worked with them. This is the changed bit of JVMS 4.10.2.2.
    /// </summary>
    public bool IsChanged { get; set; }

    /// <summary>
    /// Gets or sets whether the analyzer has already come here in its current pass over the code.
    /// </summary>
    public bool IsVisited { get; set; }

    /// <summary>
    /// Makes this a merge point about which nothing is known yet. The object may have been one of another method before.
    /// </summary>
    /// <param name="number"></param>
    /// <param name="instructionIndex"></param>
    /// <param name="isDeclared"></param>
    public void Reset(int number, int instructionIndex, bool isDeclared)
    {
        (Number, InstructionIndex, IsDeclared) = (number, instructionIndex, isDeclared);
        (FirstValueIndex, LocalCount, StackCount) = (0, 0, 0);
        HasTypes = HasUnusableStackValue = IsThisUninitialized = IsUnreachable = IsChanged = IsVisited = false;
    }

    /// <summary>
    /// Says which types belong to the merge point.
    /// </summary>
    /// <param name="firstValueIndex"></param>
    /// <param name="localCount"></param>
    /// <param name="stackCount"></param>
    public void SetValues(int firstValueIndex, int localCount, int stackCount)
    {
        (FirstValueIndex, LocalCount, StackCount) = (firstValueIndex, localCount, stackCount);
        HasTypes = true;
    }

}
