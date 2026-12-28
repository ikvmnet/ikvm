namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// A place where a fault or finally handler has finished its work, so that the exception is thrown again. There can be several of them.
/// </summary>
/// <param name="InstructionIndex">The index of the instruction that loads the exception, or of the athrow if it is on the stack.</param>
sealed record class LayoutFaultExit(int InstructionIndex) : LayoutItem;
