using System;
using System.Collections.Generic;
using System.Linq;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Puts the code of a method together by hand, without a class file. Every instruction counts as one byte, so its offset is the same as its index.
/// </summary>
/// <remarks>
/// Branches, exception tables and expected results name an instruction by its index. In the tests, the number at the end of a line is that of the first
/// instruction in the line.
/// </remarks>
sealed class TestCode
{

    readonly JvmCodeBuilder _builder = new();
    readonly List<JvmExceptionTableEntry> _exceptionTable = [];

    /// <summary>
    /// Gets the offset of the next instruction.
    /// </summary>
    BytecodeOffset NextOffset => new(_builder.Instructions.Length);

    /// <summary>
    /// Adds instructions without operands.
    /// </summary>
    /// <param name="opCodes"></param>
    /// <returns></returns>
    public TestCode Add(params OpCode[] opCodes)
    {
        foreach (var opCode in opCodes)
            _builder.Add(JvmInstruction.Create(opCode, NextOffset));

        return this;
    }

    /// <summary>
    /// Adds an instruction that pushes an int.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public TestCode AddInt32(int value)
    {
        _builder.Add(JvmInstruction.CreateInt32Constant(NextOffset, value));
        return this;
    }

    /// <summary>
    /// Adds an instruction that works with a local variable.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="localIndex"></param>
    /// <returns></returns>
    public TestCode AddLocal(OpCode opCode, int localIndex)
    {
        _builder.HasSubroutines |= opCode == OpCode.Ret;
        _builder.StoresIntoLocal0 |= localIndex == 0 && opCode is >= OpCode.Istore and <= OpCode.Astore;
        _builder.Add(JvmInstruction.CreateLocalAccess(opCode, NextOffset, localIndex));
        return this;
    }

    /// <summary>
    /// Adds an instruction that names a class, a field or a method.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    public TestCode AddConstant(OpCode opCode, int constantIndex)
    {
        _builder.Add(JvmInstruction.CreateSymbolicReference(opCode, NextOffset, constantIndex));
        return this;
    }

    /// <summary>
    /// Adds an instruction that pushes a constant which still has to be resolved.
    /// </summary>
    /// <param name="kind"></param>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    public TestCode AddUnresolvedConstant(ConstantKind kind, int constantIndex)
    {
        _builder.Add(JvmInstruction.CreateUnresolvedConstant(NextOffset, kind, constantIndex));
        return this;
    }

    /// <summary>
    /// Adds a branch.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="target">The index of the instruction that it leads to.</param>
    /// <returns></returns>
    public TestCode AddBranch(OpCode opCode, int target)
    {
        _builder.HasSubroutines |= opCode == OpCode.Jsr;
        _builder.AddBranch(JvmInstruction.CreateBranch(opCode, NextOffset, target));
        return this;
    }

    /// <summary>
    /// Adds an entry to the exception table.
    /// </summary>
    /// <param name="start">The index of the first instruction that is protected.</param>
    /// <param name="end">The index of the first one that isn't any more.</param>
    /// <param name="handler">The index of the first instruction of the handler.</param>
    /// <param name="catchType">The constant for the class of the exceptions, or 0 for all of them.</param>
    /// <returns></returns>
    public TestCode Catch(int start, int end, int handler, int catchType = 0)
    {
        _exceptionTable.Add(new(start, end, handler, catchType));
        return this;
    }

    /// <summary>
    /// Gets the code. Nothing can be added any more.
    /// </summary>
    /// <returns></returns>
    public JvmCode ToCode()
    {
        using (_builder)
        {
            _builder.Add(JvmInstruction.CreateEndOfCode(NextOffset));
            return _builder.ToCode(_exceptionTable.ToArray());
        }
    }

    /// <summary>
    /// Lists the instructions of a method, each with its local variable or with the index of the instruction that it branches to.
    /// </summary>
    /// <param name="code"></param>
    /// <returns></returns>
    public static string[] GetInstructions(JvmCode code)
    {
        return code.GetRange(0, code.Count).ToArray().Select(getText).ToArray();

        static string getText(JvmInstruction instruction) =>
            instruction.IsBranch ? $"{instruction.OpCode} {instruction.BranchTarget}"
            : instruction.AccessesLocal || instruction.OpCode == OpCode.Ret ? $"{instruction.OpCode} {instruction.LocalIndex}"
            : instruction.OpCode.ToString();
    }

    /// <summary>
    /// Gets what an analyzer would say about each instruction of a method without values on the operand stack and without merge points: only whether
    /// it can be executed.
    /// </summary>
    /// <param name="code"></param>
    /// <returns></returns>
    public static InstructionState[] GetStates(JvmCode code)
    {
        var isReachable = new bool[code.Count + 1];
        var stepCount = 0L;
        Reachability.Find(code, start: 0, isReachable, ref stepCount);
        return Array.ConvertAll(isReachable, reachable => new InstructionState { IsReachable = reachable });
    }

}
