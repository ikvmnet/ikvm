using System;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The decoded code of a method (JVMS 4.9): its instructions and its exception table. Instructions are named by their index.
/// </summary>
/// <remarks>
/// It never changes. A step that wants something else to be executed creates another one with <see cref="WithInstructions"/>.
/// </remarks>
sealed class JvmCode
{

    /// <summary>
    /// How many instructions <see cref="IsEndlessLoop"/> looks at.
    /// </summary>
    const int MaxLoopLength = 100;

    readonly JvmInstruction[] _instructions;
    readonly JvmSwitchCase[] _switchTargets;
    readonly JvmExceptionTableEntry[] _exceptionTable;
    readonly byte[] _incomingBranchCounts;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="instructions">The instructions. The last one is the end of the code.</param>
    /// <param name="switchTargets">The targets of all switches. Each switch has its default target first, followed by its cases.</param>
    /// <param name="exceptionTable">The entries of the exception table in the order in which the JVM searches them for a handler.</param>
    /// <param name="incomingBranchCounts">How many branches and exception handlers lead to each instruction.</param>
    /// <param name="storesIntoLocal0">Whether an instruction stores into local variable 0.</param>
    /// <param name="hasSubroutines">Whether there is a jsr or a ret in the class file.</param>
    public JvmCode(JvmInstruction[] instructions, JvmSwitchCase[] switchTargets, JvmExceptionTableEntry[] exceptionTable, byte[] incomingBranchCounts, bool storesIntoLocal0, bool hasSubroutines)
    {
        _instructions = instructions;
        _switchTargets = switchTargets;
        _exceptionTable = exceptionTable;
        _incomingBranchCounts = incomingBranchCounts;
        StoresIntoLocal0 = storesIntoLocal0;
        HasSubroutines = hasSubroutines;
    }

    #region Instructions

    /// <summary>
    /// Gets the number of instructions.
    /// </summary>
    public int Count => _instructions.Length - 1;

    /// <summary>
    /// Gets an instruction. The one at <see cref="Count"/> is the end of the code.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public ref readonly JvmInstruction this[int index] => ref _instructions[index];

    /// <summary>
    /// Gets the instructions from one index up to another.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="end"></param>
    /// <returns></returns>
    public ReadOnlySpan<JvmInstruction> GetRange(int start, int end) => new(_instructions, start, end - start);

    /// <summary>
    /// Finds the instruction that starts at a bytecode offset. Returns -1 if there is none. If the subroutines have been inlined, several
    /// instructions can have the same offset, and nothing can be found any more.
    /// </summary>
    /// <param name="offset"></param>
    /// <returns></returns>
    public int FindInstruction(BytecodeOffset offset) => FindInstruction(GetRange(0, Count), offset);

    /// <summary>
    /// Finds the instruction that starts at a bytecode offset. Returns -1 if there is none.
    /// </summary>
    /// <param name="instructions">The instructions of a method in the order of their offsets.</param>
    /// <param name="offset"></param>
    /// <returns></returns>
    public static int FindInstruction(ReadOnlySpan<JvmInstruction> instructions, BytecodeOffset offset)
    {
        int low = 0, high = instructions.Length - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var distance = offset.Value - instructions[middle].Offset.Value;
            if (distance == 0)
                return middle;

            if (distance > 0)
                low = middle + 1;
            else
                high = middle - 1;
        }

        return -1;
    }

    /// <summary>
    /// Gets a copy of the instructions with the end of the code, for <see cref="WithInstructions"/>.
    /// </summary>
    /// <returns></returns>
    public JvmInstruction[] CopyInstructions() => _instructions.AsSpan().ToArray();

    /// <summary>
    /// Gets the same code with other instructions. Everything else stays as it is, also how many branches the class file has to each instruction.
    /// </summary>
    /// <param name="instructions">As many instructions as before.</param>
    /// <returns></returns>
    public JvmCode WithInstructions(JvmInstruction[] instructions) => new(instructions, _switchTargets, _exceptionTable, _incomingBranchCounts, StoresIntoLocal0, HasSubroutines);

    /// <summary>
    /// Gets whether an instruction stores into local variable 0. Then "this" may no longer be there in an instance method.
    /// </summary>
    public bool StoresIntoLocal0 { get; }

    /// <summary>
    /// Gets whether the class file contains jsr or ret in this method.
    /// </summary>
    public bool HasSubroutines { get; }

    #endregion

    #region Control flow

    /// <summary>
    /// Gets the entries of the exception table in the order in which the JVM searches them for a handler.
    /// </summary>
    public ReadOnlySpan<JvmExceptionTableEntry> ExceptionTable => _exceptionTable;

    /// <summary>
    /// Gets the instructions that an instruction can branch to. The one after it isn't among them, and exceptions don't count.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public BranchTargets GetBranchTargets(int index)
    {
        ref readonly var instruction = ref _instructions[index];
        return instruction.IsBranch ? new(instruction.BranchTarget)
            : instruction.IsSwitch ? new(_switchTargets.AsSpan(instruction.FirstSwitchTargetIndex, instruction.SwitchCaseCount + 1))
            : default;
    }

    /// <summary>
    /// Gets the cases of a switch, ordered by their keys.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    public ReadOnlySpan<JvmSwitchCase> GetSwitchCases(in JvmInstruction instruction) => new(_switchTargets, instruction.FirstSwitchTargetIndex + 1, instruction.SwitchCaseCount);

    /// <summary>
    /// Gets the index of the instruction that a switch leads to if no case matches.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    public int GetDefaultTarget(in JvmInstruction instruction) => _switchTargets[instruction.FirstSwitchTargetIndex].Target;

    /// <summary>
    /// Gets the number of branches and exception handlers that lead to an instruction in the class file. No more than <see cref="byte.MaxValue"/>
    /// are counted.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public int GetIncomingBranchCount(int index) => _incomingBranchCounts[index];

    /// <summary>
    /// Gets whether a goto leads back to itself through others. One that leads to itself directly is an ordinary branch.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool IsEndlessLoop(int index)
    {
        var next = _instructions[index].BranchTarget;
        if (next == index)
            return false;

        for (var i = 0; i < MaxLoopLength && next != index && _instructions[next].OpCode is OpCode.Goto or OpCode.Nop; i++)
            next = _instructions[next].OpCode == OpCode.Goto ? _instructions[next].BranchTarget : next + 1;

        return next == index;
    }

    #endregion

}
