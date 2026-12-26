using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Compiler;

/// <summary>
/// The instructions of a method as one pass of the compiler sees them: the method's own, until the pass patches one.
/// The first patch copies them, because the other passes over the method must not see it.
/// </summary>
sealed class PassInstructions
{

    Instruction[] _instructions;
    bool _isCopy;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="instructions">The method's own instructions.</param>
    internal PassInstructions(Instruction[] instructions)
    {
        _instructions = instructions;
    }

    internal int Length => _instructions.Length;

    internal ref readonly Instruction this[int index] => ref _instructions[index];

    /// <summary>
    /// Patches the opcode of an instruction for the rest of the pass.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="opcode"></param>
    internal void PatchOpCode(int index, NormalizedOpCode opcode)
    {
        if (_isCopy == false)
        {
            _instructions = (Instruction[])_instructions.Clone();
            _isCopy = true;
        }

        _instructions[index].PatchOpCode(opcode);
    }

}
