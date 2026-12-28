using System;
using System.Diagnostics;

using IKVM.ByteCode;
using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The decoded code of a method (JVMS 4.9): its instructions and its exception table. Instructions are named by their index.
/// </summary>
/// <remarks>
/// One object is used for one method after the other.
/// </remarks>
sealed class JvmCode : IDisposable
{

    readonly ArrayBuilder<JvmInstruction> _instructions = new();

    /// <summary>
    /// The indexes of the instructions that branch to a single target. With the targets of the switches these are all branches.
    /// </summary>
    readonly ArrayBuilder<int> _branches = new();

    /// <summary>
    /// How many branches and exception handlers lead to each instruction. <see cref="CountIncomingBranches"/> fills this.
    /// </summary>
    readonly ArrayBuilder<byte> _incomingBranchCounts = new();

    /// <summary>
    /// The targets of all switches. Each switch has its default target first, followed by its cases.
    /// </summary>
    readonly ArrayBuilder<JvmSwitchCase> _switchTargets = new();

    /// <summary>
    /// Prepares for another method. The code of the previous one is discarded.
    /// </summary>
    public void Clear()
    {
        _instructions.Clear();
        _branches.Clear();
        _incomingBranchCounts.Clear();
        _switchTargets.Clear();
        ExceptionTable = [];
        StoresIntoLocal0 = HasSubroutines = false;
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _instructions.Dispose();
        _branches.Dispose();
        _incomingBranchCounts.Dispose();
        _switchTargets.Dispose();
    }

    #region Instructions

    /// <summary>
    /// Gets the number of instructions.
    /// </summary>
    public int Count => _instructions.Count - 1;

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
    public ReadOnlySpan<JvmInstruction> GetRange(int start, int end) => _instructions.AsSpan(start, end - start);

    /// <summary>
    /// Appends an instruction that isn't a branch with a single target. For those there is <see cref="AddBranch"/>.
    /// </summary>
    /// <param name="instruction"></param>
    public void Add(in JvmInstruction instruction)
    {
        Debug.Assert(!instruction.IsBranch);
        _instructions.Add(instruction);
    }

    /// <summary>
    /// Appends a branch with a single target.
    /// </summary>
    /// <param name="branch"></param>
    public void AddBranch(in JvmInstruction branch)
    {
        _branches.Add(_instructions.Count);
        _instructions.Add(branch);
    }

    /// <summary>
    /// Replaces an instruction by another one.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="instruction"></param>
    public void Replace(int index, in JvmInstruction instruction) => _instructions[index] = instruction;

    /// <summary>
    /// Finds the instruction that starts at a bytecode offset. Returns -1 if there is none. If the subroutines have been inlined, several
    /// instructions can have the same offset, and nothing can be found any more.
    /// </summary>
    /// <param name="offset"></param>
    /// <returns></returns>
    public int FindInstruction(BytecodeOffset offset)
    {
        int low = 0, high = Count - 1;
        while (low <= high)
        {
            var middle = (low + high) / 2;
            var distance = offset.Value - _instructions[middle].Offset.Value;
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
    /// Gets or sets whether an instruction stores into local variable 0. Then "this" may no longer be there in an instance method.
    /// </summary>
    public bool StoresIntoLocal0 { get; set; }

    /// <summary>
    /// Gets or sets whether the class file contains jsr or ret in this method.
    /// </summary>
    public bool HasSubroutines { get; set; }

    #endregion

    #region Control flow

    /// <summary>
    /// Gets or sets the entries of the exception table in the order in which the JVM searches them for a handler.
    /// </summary>
    public JvmExceptionTableEntry[] ExceptionTable { get; set; } = [];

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
    public ReadOnlySpan<JvmSwitchCase> GetSwitchCases(in JvmInstruction instruction) => _switchTargets.AsSpan(instruction.FirstSwitchTargetIndex + 1, instruction.SwitchCaseCount);

    /// <summary>
    /// Gets the index of the instruction that a switch leads to if no case matches.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    public int GetDefaultTarget(in JvmInstruction instruction) => _switchTargets[instruction.FirstSwitchTargetIndex].Target;

    /// <summary>
    /// Appends a target of a switch and returns its index among all switch targets.
    /// </summary>
    /// <param name="key"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    public int AddSwitchTarget(int key, int target)
    {
        _switchTargets.Add(new(key, target));
        return _switchTargets.Count - 1;
    }

    /// <summary>
    /// Gives all branches and switches the indexes of the instructions that they lead to. Before that they have bytecode offsets as their targets.
    /// </summary>
    /// <param name="getIndex">Gets the index of the instruction at an offset.</param>
    public void ResolveBranchTargets(Func<BytecodeOffset, int> getIndex)
    {
        foreach (var index in _branches.AsSpan())
            _instructions[index] = _instructions[index].WithBranchTarget(getIndex(new(_instructions[index].BranchTarget)));

        foreach (ref var target in _switchTargets.AsSpan())
            target = target with { Target = getIndex(new(target.Target)) };
    }

    /// <summary>
    /// Gets the number of branches and exception handlers that lead to an instruction. No more than <see cref="byte.MaxValue"/> are
    /// counted.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public int GetIncomingBranchCount(int index) => _incomingBranchCounts[index];

    /// <summary>
    /// Finds out how many branches lead to each instruction. This has to be called when the code is complete.
    /// </summary>
    public void CountIncomingBranches()
    {
        _incomingBranchCounts.Clear();
        _incomingBranchCounts.AddDefault(_instructions.Count);

        foreach (var index in _branches.AsSpan())
        {
            AddIncomingBranch(_instructions[index].BranchTarget);

            // a subroutine can return with any number of ret instructions, so its return target counts as if there were two
            if (_instructions[index] is { OpCode: OpCode.Jsr, SubroutineReturnTarget: > 0 } jsr)
            {
                AddIncomingBranch(jsr.SubroutineReturnTarget);
                AddIncomingBranch(jsr.SubroutineReturnTarget);
            }
        }

        foreach (var target in _switchTargets.AsSpan())
            AddIncomingBranch(target.Target);

        foreach (var entry in ExceptionTable)
            AddIncomingBranch(entry.Handler);
    }

    /// <summary>
    /// Counts one branch that leads to an instruction.
    /// </summary>
    /// <param name="target"></param>
    void AddIncomingBranch(int target)
    {
        ref var count = ref _incomingBranchCounts[target];
        if (count < byte.MaxValue)
            count++;
    }

    #endregion

}
