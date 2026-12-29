using System;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// An entry of the LocalVariableTable attribute (JVMS 4.7.13): where in the code a local variable holds the value of a variable of the
/// source.
/// </summary>
/// <param name="StartOffset">The bytecode offset at which the scope begins.</param>
/// <param name="EndOffset">The bytecode offset at which it ends.</param>
/// <param name="LocalIndex"></param>
/// <param name="Name">The constant with the name of the variable.</param>
/// <param name="Variable">The CIL variable with its value, or <see cref="CilVariable.None"/> if nothing is ever stored in it.</param>
readonly record struct LocalVariableScope(BytecodeOffset StartOffset, BytecodeOffset EndOffset, int LocalIndex, Utf8ConstantHandle Name, CilVariable Variable = default) : IComparable<LocalVariableScope>
{

    /// <inheritdoc />
    /// <remarks>
    /// The scopes are in the order in which they begin. Of two that begin at the same place the longer one comes first, because the other one is
    /// nested in it.
    /// </remarks>
    public int CompareTo(LocalVariableScope other) => (StartOffset.Value, -EndOffset.Value).CompareTo((other.StartOffset.Value, -other.EndOffset.Value));

    /// <summary>
    /// Gets whether an instruction belongs to the scope.
    /// </summary>
    /// <param name="offset">Its bytecode offset.</param>
    /// <returns></returns>
    public bool Contains(BytecodeOffset offset) => offset >= StartOffset && offset < EndOffset;

}
