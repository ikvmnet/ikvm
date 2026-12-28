namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The beginning of a try block.
/// </summary>
/// <param name="InstructionIndex">The index of its first instruction.</param>
sealed record class LayoutTryBegin(int InstructionIndex) : LayoutItem;
