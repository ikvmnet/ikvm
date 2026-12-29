using IKVM.ByteCode;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// A part of a method in the order in which it is written: instructions, or the border of a try block.
/// </summary>
/// <param name="Kind">What the item is. It also decides what the other values are.</param>
/// <param name="Start">The index of the first instruction.</param>
/// <param name="End">The index after the last instruction, if the item is about several.</param>
/// <param name="CatchType">The constant for the class of the exceptions that a catch handler gets, or nil for all of them.</param>
readonly record struct LayoutItem(LayoutItemKind Kind, int Start = 0, int End = 0, ClassConstantHandle CatchType = default);
