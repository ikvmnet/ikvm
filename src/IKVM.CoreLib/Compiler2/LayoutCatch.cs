namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The end of a try block, and its whole catch handler. That only hands the exception over to the handler of the Java code, which stands
/// elsewhere as ordinary code.
/// </summary>
/// <param name="Handler">The index of the first instruction of the handler of the Java code.</param>
/// <param name="CatchType">The constant for the class of the exceptions, or 0 for all of them.</param>
sealed record class LayoutCatch(int Handler, int CatchType) : LayoutItem;
