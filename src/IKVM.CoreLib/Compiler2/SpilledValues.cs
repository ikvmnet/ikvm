using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// The CIL variables that hold the topmost values of the operand stack for a while.
/// </summary>
/// <param name="First">The variable of the topmost value. Those of the values below it have been added directly after this one.</param>
readonly record struct SpilledValues(CilVariable First)
{

    /// <summary>
    /// Gets the variable of a value.
    /// </summary>
    /// <param name="stackIndex">The position of the value on the operand stack. The topmost one has the position 0.</param>
    /// <returns></returns>
    public CilVariable this[int stackIndex] => new(First.Number + stackIndex);

}
