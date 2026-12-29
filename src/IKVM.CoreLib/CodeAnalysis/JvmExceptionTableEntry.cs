using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// An entry of the exception table (JVMS 4.7.3), which describes one exception handler.
/// </summary>
/// <param name="Start">The index of the first instruction that the handler is active for.</param>
/// <param name="End">The index of the first instruction after those that the handler is active for.</param>
/// <param name="Handler">The index of the first instruction of the handler.</param>
/// <param name="CatchType">The constant for the class of exceptions that the handler catches, or nil if it catches all of them.</param>
readonly record struct JvmExceptionTableEntry(int Start, int End, int Handler, ClassConstantHandle CatchType)
{

    /// <summary>
    /// Gets whether the handler is active for an instruction.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool Covers(int index) => index >= Start && index < End;

    /// <summary>
    /// Gets whether two entries have the same handler and catch the same exceptions. Java compilers write several such entries if the
    /// protected range has gaps.
    /// </summary>
    /// <param name="other"></param>
    /// <returns></returns>
    public bool HasSameHandlerAs(in JvmExceptionTableEntry other) => Handler == other.Handler && CatchType == other.CatchType;

}
