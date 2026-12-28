namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// A part of a method in the order in which it is written: instructions, or the border of a try block.
/// </summary>
/// <remarks>
/// It is one of these: <see cref="LayoutInstructions"/>, <see cref="LayoutTryBegin"/>, <see cref="LayoutCatch"/>, <see cref="LayoutFaultBegin"/>,
/// <see cref="LayoutFaultExit"/> or <see cref="LayoutTryEnd"/>.
/// </remarks>
abstract record class LayoutItem;
