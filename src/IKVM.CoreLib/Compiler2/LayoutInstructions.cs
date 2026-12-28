namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// Instructions of the Java code that are written one after the other.
/// </summary>
/// <param name="Start">The index of the first one.</param>
/// <param name="End">The index after the last one.</param>
sealed record class LayoutInstructions(int Start, int End) : LayoutItem;
