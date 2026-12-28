using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// An entry of the LocalVariableTable attribute (JVMS 4.7.13): where in the code a local variable holds the value of a variable of the
/// source.
/// </summary>
/// <param name="StartOffset">The bytecode offset at which the scope begins.</param>
/// <param name="EndOffset">The bytecode offset at which it ends.</param>
/// <param name="LocalIndex"></param>
/// <param name="NameConstant">The constant with the name of the variable.</param>
/// <param name="Variable">The CIL variable with its value, or <see cref="CilVariable.None"/> if nothing is ever stored in it.</param>
readonly record struct LocalVariableScope(BytecodeOffset StartOffset, BytecodeOffset EndOffset, int LocalIndex, int NameConstant, CilVariable Variable = default)
{

    /// <summary>
    /// Gets whether an instruction belongs to the scope.
    /// </summary>
    /// <param name="offset">Its bytecode offset.</param>
    /// <returns></returns>
    public bool Contains(BytecodeOffset offset) => offset >= StartOffset && offset < EndOffset;

}
