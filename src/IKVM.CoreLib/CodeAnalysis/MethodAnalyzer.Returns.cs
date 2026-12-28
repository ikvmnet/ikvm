using System.Collections.Generic;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

partial class MethodAnalyzer<TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// The number of values on the operand stack when a subroutine is called, by the bytecode offset of its first instruction.
    /// </summary>
    readonly Dictionary<BytecodeOffset, int> _subroutineStackCounts = [];

    /// <summary>
    /// The instruction that each ret goes on with.
    /// </summary>
    readonly Dictionary<int, int> _returnTargets = [];

    /// <summary>
    /// Verifies a return from the method.
    /// </summary>
    /// <param name="opCode"></param>
    void Return(OpCode opCode)
    {
        if (_isThisUninitialized && _classSystem.IsConstructor(_method))
            throw CreateException("Constructor must call super() or this() before return");

        var kind = _returnType.Kind;
        if (opCode == OpCode.Return)
        {
            if (kind != JvmTypeKind.Void)
                throw CreateException("Method expects a return value");

            return;
        }

        if (kind == JvmTypeKind.Void)
            throw CreateException("Method does not expect a return value");

        var isRightInstruction = opCode switch
        {
            OpCode.Ireturn => _returnType.IsInt,
            OpCode.Lreturn => kind == JvmTypeKind.Long,
            OpCode.Freturn => kind == JvmTypeKind.Float,
            OpCode.Dreturn => kind == JvmTypeKind.Double,
            _ => kind == JvmTypeKind.Object,
        };

        if (!isRightInstruction)
            throw CreateException($"Bad return type: the method returns {GetDisplayName(_returnType)}");

        CheckStoredValue(_returnType);
        Pop();
    }

    /// <summary>
    /// Verifies jsr. A subroutine must always be called with the same number of values on the stack.
    /// </summary>
    /// <param name="instruction"></param>
    void CallSubroutine(in JvmInstruction instruction)
    {
        var subroutine = _code[instruction.BranchTarget].Offset;
        if (!_subroutineStackCounts.TryGetValue(subroutine, out var count))
            _subroutineStackCounts.Add(subroutine, count = _stackEntries[_stack].Count);

        if (count != _stackEntries[_stack].Count)
            throw CreateException($"Inconsistent stack height {_stackEntries[_stack].Count} != {count}");

        Push(_types.GetReturnAddress(instruction.SubroutineReturnTarget));
    }

    /// <summary>
    /// Verifies ret.
    /// </summary>
    /// <param name="localIndex"></param>
    void ReturnFromSubroutine(int localIndex)
    {
        // without a target the address comes from a jsr whose subroutine calls itself
        var address = _locals[localIndex].Type;
        var target = address.Kind == JvmTypeKind.ReturnAddress ? address.Instruction : 0;
        if (target == 0)
            throw CreateException($"Bad local variable type: expected a return address in local variable {localIndex}, found {GetDisplayName(address)}");

        _returnTargets[_index] = target;
        MergeInto(target);
    }

    /// <summary>
    /// Replaces jsr and ret by goto. Every call of a subroutine has a copy of its own, so each of them always leads to the same
    /// instruction.
    /// </summary>
    void ReplaceSubroutineInstructions()
    {
        var instructions = _code.CopyInstructions();
        for (var i = 0; i < _code.Count; i++)
            if (_code[i].OpCode == OpCode.Jsr)
                instructions[i] = JvmInstruction.CreateBranch(OpCode.Goto, _code[i].Offset, _code[i].BranchTarget);

        foreach (var (index, target) in _returnTargets)
            instructions[index] = JvmInstruction.CreateBranch(OpCode.Goto, _code[index].Offset, target);

        _code = _code.WithInstructions(instructions);
    }

}
