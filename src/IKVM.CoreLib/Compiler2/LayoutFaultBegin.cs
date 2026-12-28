namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The end of a try block and the beginning of its fault or finally handler. The instructions of the handler are the next items.
/// </summary>
/// <param name="Handler"></param>
/// <param name="IsFinally">Whether the instructions are also executed if no exception is thrown.</param>
sealed record class LayoutFaultBegin(FaultHandler Handler, bool IsFinally) : LayoutItem;
