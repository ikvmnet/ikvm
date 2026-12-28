using System;
using System.Diagnostics;

using IKVM.ByteCode;
using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Collects the instructions of a method for a <see cref="JvmCode"/>.
/// </summary>
/// <remarks>
/// One object is used for one method after the other.
/// </remarks>
sealed class JvmCodeBuilder : IDisposable
{

    readonly ArrayBuilder<JvmInstruction> _instructions = new();

    /// <summary>
    /// The indexes of the instructions that branch to a single target. With the targets of the switches these are all branches.
    /// </summary>
    readonly ArrayBuilder<int> _branches = new();

    /// <summary>
    /// The targets of all switches. Each switch has its default target first, followed by its cases.
    /// </summary>
    readonly ArrayBuilder<JvmSwitchCase> _switchTargets = new();

    /// <summary>
    /// Gets or sets whether an instruction stores into local variable 0.
    /// </summary>
    public bool StoresIntoLocal0 { get; set; }

    /// <summary>
    /// Gets or sets whether the class file contains jsr or ret in this method.
    /// </summary>
    public bool HasSubroutines { get; set; }

    /// <summary>
    /// Prepares for another method. The instructions of the previous one are discarded.
    /// </summary>
    public void Clear()
    {
        _instructions.Clear();
        _branches.Clear();
        _switchTargets.Clear();
        StoresIntoLocal0 = HasSubroutines = false;
    }

    /// <summary>
    /// Returns the rented arrays to the pool. The object can still be used.
    /// </summary>
    public void Dispose()
    {
        _instructions.Dispose();
        _branches.Dispose();
        _switchTargets.Dispose();
    }

    /// <summary>
    /// Gets the instructions that have been added so far.
    /// </summary>
    public ReadOnlySpan<JvmInstruction> Instructions => _instructions.AsSpan();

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
    /// <returns>Its index.</returns>
    public int AddBranch(in JvmInstruction branch)
    {
        var index = _instructions.Count;
        _branches.Add(index);
        _instructions.Add(branch);
        return index;
    }

    /// <summary>
    /// Sets what a branch leads to.
    /// </summary>
    /// <param name="index">The index of the branch.</param>
    /// <param name="target">The index of the instruction that it leads to.</param>
    public void SetBranchTarget(int index, int target) => _instructions[index] = _instructions[index].WithBranchTarget(target);

    /// <summary>
    /// Appends a target of a switch.
    /// </summary>
    /// <param name="key"></param>
    /// <param name="target">The index of the instruction that the case leads to.</param>
    /// <returns>Its index among all switch targets.</returns>
    public int AddSwitchTarget(int key, int target)
    {
        _switchTargets.Add(new(key, target));
        return _switchTargets.Count - 1;
    }

    /// <summary>
    /// Sets what a case of a switch leads to.
    /// </summary>
    /// <param name="index">The index of the target among all switch targets.</param>
    /// <param name="target">The index of the instruction that the case leads to.</param>
    public void SetSwitchTarget(int index, int target) => _switchTargets[index] = _switchTargets[index] with { Target = target };

    /// <summary>
    /// Creates the code. The end of the code has to be the last instruction.
    /// </summary>
    /// <param name="exceptionTable"></param>
    /// <returns></returns>
    public JvmCode ToCode(JvmExceptionTableEntry[] exceptionTable) =>
        new(_instructions.ToArray(), _switchTargets.ToArray(), exceptionTable, CountIncomingBranches(exceptionTable), StoresIntoLocal0, HasSubroutines);

    /// <summary>
    /// Finds out how many branches and exception handlers lead to each instruction. No more than <see cref="byte.MaxValue"/> are counted.
    /// </summary>
    /// <param name="exceptionTable"></param>
    /// <returns></returns>
    byte[] CountIncomingBranches(JvmExceptionTableEntry[] exceptionTable)
    {
        var counts = new byte[_instructions.Count];
        foreach (var index in _branches.AsSpan())
        {
            AddIncomingBranch(counts, _instructions[index].BranchTarget);

            // a subroutine can return with any number of ret instructions, so its return target counts as if there were two
            if (_instructions[index] is { OpCode: OpCode.Jsr, SubroutineReturnTarget: > 0 } jsr)
            {
                AddIncomingBranch(counts, jsr.SubroutineReturnTarget);
                AddIncomingBranch(counts, jsr.SubroutineReturnTarget);
            }
        }

        foreach (var target in _switchTargets.AsSpan())
            AddIncomingBranch(counts, target.Target);

        foreach (var entry in exceptionTable)
            AddIncomingBranch(counts, entry.Handler);

        return counts;
    }

    /// <summary>
    /// Counts one branch that leads to an instruction.
    /// </summary>
    /// <param name="counts"></param>
    /// <param name="target"></param>
    static void AddIncomingBranch(byte[] counts, int target)
    {
        if (counts[target] < byte.MaxValue)
            counts[target]++;
    }

}
