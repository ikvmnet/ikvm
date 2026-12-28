namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What the analyzer knows about a merge point while it is working on the method. In the end <see cref="MergePoint"/> is made of it.
/// </summary>
struct MergePointState
{

    /// <summary>
    /// The number of the merge point.
    /// </summary>
    public int Number;

    /// <summary>
    /// The index of the instruction.
    /// </summary>
    public int InstructionIndex;

    /// <summary>
    /// The index of the first of its values among those of all merge points.
    /// </summary>
    public int FirstValueIndex;

    /// <summary>
    /// The number of local variables from the first one to the last one that can be used here. Their values come first.
    /// </summary>
    public int LocalCount;

    /// <summary>
    /// The number of values on the operand stack. They follow those of the local variables, beginning with the bottom of the stack.
    /// </summary>
    public int StackCount;

    /// <summary>
    /// Whether the class file declares the types. Then everything that arrives here has to be assignable to them.
    /// </summary>
    public bool IsDeclared;

    /// <summary>
    /// Whether the types are known, because they are declared or because something has arrived here.
    /// </summary>
    public bool HasTypes;

    /// <summary>
    /// Whether the class file declares a value on the operand stack as top.
    /// </summary>
    public bool HasUnusableStackValue;

    /// <summary>
    /// Whether this is a constructor that hasn't called another constructor yet (flagThisUninit in JVMS 4.10.1.4).
    /// </summary>
    public bool IsThisUninitialized;

    /// <summary>
    /// Whether nothing can ever lead here, because a stack map frame declares an uninitialized "this" in a method that is no constructor.
    /// </summary>
    public bool IsUnreachable;

    /// <summary>
    /// Whether the types have changed since the analyzer has worked with them. This is the changed bit of JVMS 4.10.2.2.
    /// </summary>
    public bool IsChanged;

    /// <summary>
    /// Whether the analyzer has already come here in its current walk over the code.
    /// </summary>
    public bool IsVisited;

}
