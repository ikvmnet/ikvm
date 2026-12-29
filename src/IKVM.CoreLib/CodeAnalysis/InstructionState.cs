namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What the analyzer has found out about an instruction, except for the types.
/// </summary>
/// <remarks>
/// The type with the same name in IKVM.CoreLib.Verification belongs to MethodVerifier, which the existing compiler uses.
/// </remarks>
struct InstructionState
{

    /// <summary>
    /// Whether the instruction can be executed at all. If not, only <see cref="BeginsExceptionRange"/> and <see cref="MergePointNumber"/> say
    /// something.
    /// </summary>
    public bool IsReachable;

    /// <summary>
    /// Whether an entry of the exception table begins with the instruction.
    /// </summary>
    public bool BeginsExceptionRange;

    /// <summary>
    /// Whether the instruction belongs to a constructor that hasn't called another constructor yet.
    /// </summary>
    public bool IsThisUninitialized;

    /// <summary>
    /// The number of operands that have to be converted. <see cref="MethodAnalysis{TJvmType}.GetConversions"/> gets them.
    /// </summary>
    public ushort ConversionCount;

    /// <summary>
    /// The index of the first of these conversions among those of the whole method.
    /// </summary>
    public int FirstConversionIndex;

    /// <summary>
    /// The number of the topmost value on the operand stack before the instruction is executed among all values of the method. 0
    /// means that the stack is empty. <see cref="MethodAnalysis{TJvmType}.GetIncomingStack"/> gets the stack.
    /// </summary>
    public int IncomingStackTop;

    /// <summary>
    /// The number of the topmost value on the operand stack that the instruction leaves to all instructions which can follow it. 0 means that
    /// the stack is empty. <see cref="MethodAnalysis{TJvmType}.GetOutgoingStack"/> gets the stack.
    /// </summary>
    public int OutgoingStackTop;

    /// <summary>
    /// The CIL variable for the local variable that the instruction loads, stores or increments.
    /// </summary>
    public CilVariable Variable;

    /// <summary>
    /// The number of the merge point at the instruction, or 0 if only the instruction before it leads here.
    /// <see cref="MethodAnalysis{TJvmType}.GetMergePoint"/> gets the merge point.
    /// </summary>
    public int MergePointNumber;

}
