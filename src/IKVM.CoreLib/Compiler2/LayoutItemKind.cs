namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// What a <see cref="LayoutItem"/> is.
/// </summary>
enum LayoutItemKind : byte
{

    /// <summary>
    /// Instructions of the Java code that are written one after the other, from <see cref="LayoutItem.Start"/> up to <see cref="LayoutItem.End"/>.
    /// </summary>
    Instructions,

    /// <summary>
    /// The beginning of a try block. <see cref="LayoutItem.Start"/> is its first instruction.
    /// </summary>
    TryBegin,

    /// <summary>
    /// The end of a try block, and its whole catch handler. That only hands the exception over to the handler of the Java code, which begins at
    /// <see cref="LayoutItem.Start"/> and stands elsewhere as ordinary code.
    /// </summary>
    Catch,

    /// <summary>
    /// The end of a try block and the beginning of its fault handler, from <see cref="LayoutItem.Start"/> up to <see cref="LayoutItem.End"/>. The
    /// instructions of the handler are the next items.
    /// </summary>
    FaultBegin,

    /// <summary>
    /// The same as <see cref="FaultBegin"/> with a finally handler, which is also executed if no exception is thrown.
    /// </summary>
    FinallyBegin,

    /// <summary>
    /// A place where a fault or finally handler has finished its work, so that the exception is thrown again. <see cref="LayoutItem.Start"/> is the
    /// instruction that loads the exception, or the athrow if it is on the stack. A handler can have several of these places.
    /// </summary>
    FaultExit,

    /// <summary>
    /// The end of the handler of a try block.
    /// </summary>
    TryEnd,

}
