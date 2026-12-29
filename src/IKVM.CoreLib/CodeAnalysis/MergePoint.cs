namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// An instruction that several control flow paths can lead to. What is known there about the local variables and the operand stack, whichever
/// path was taken, is in lists that all merge points of a method share: the class file declares these types in a stack map frame (JVMS 4.7.4), or
/// the analyzer infers them (JVMS 4.10.2.2).
/// </summary>
struct MergePoint
{

    /// <summary>
    /// The number that stands for no merge point.
    /// </summary>
    public const int None = 0;

    /// <summary>
    /// The number of the merge point. They are numbered in the order of the code, beginning with 1.
    /// </summary>
    public int Number;

    /// <summary>
    /// The index of the instruction.
    /// </summary>
    public int InstructionIndex;

    /// <summary>
    /// The index of the first of its local variables among those of all merge points. Only the analyzer has these.
    /// </summary>
    public int FirstLocalIndex;

    /// <summary>
    /// The number of local variables from the first one to the last one that can be used here.
    /// </summary>
    public int LocalCount;

    /// <summary>
    /// The index of the lowest value of its operand stack among those of all merge points.
    /// </summary>
    public int FirstStackValueIndex;

    /// <summary>
    /// The number of values on the operand stack.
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
    /// Whether the class file declares a value on the operand stack as top, because its type depends on the path. No instruction can use it then.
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
