using System;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The assertions in the code of a method. Java compilers read the static field $assertionsDisabled before each of them. If a class is compiled
/// without assertions, the value of the field is known.
/// </summary>
static class Assertions
{

    /// <summary>
    /// The number of instructions that initialize $assertionsDisabled.
    /// </summary>
    const int InitializerLength = 7;

    /// <summary>
    /// Gets the code without assertions: a goto takes the place of the condition before each of them, and nothing initializes the field.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states">The notes about the instructions. Those about the replaced instructions change.</param>
    /// <param name="statusAccesses">The indexes of the instructions that load or store $assertionsDisabled.</param>
    /// <returns></returns>
    public static JvmCode Remove(JvmCode code, Span<InstructionState> states, ReadOnlySpan<int> statusAccesses)
    {
        var instructions = code.CopyInstructions();
        foreach (var index in statusAccesses)
        {
            var initializer = index + 1 - InitializerLength;
            if (IsCondition(code, index))
            {
                instructions[index] = JvmInstruction.CreateBranch(OpCode.Goto, code[index].Offset, code[index + 1].BranchTarget);
                LeaveStack(ref states[index], states[index].IncomingStackTop);
            }
            else if (initializer >= 0 && IsInitializer(code, initializer) && states[initializer].IncomingStackTop == 0)
            {
                RemoveInitializer(code, instructions, states, initializer);
            }
        }

        return code.WithInstructions(instructions);
    }

    /// <summary>
    /// Gets whether an instruction begins the condition that Java compilers put before an assertion:
    /// <c>if (!$assertionsDisabled &amp;&amp; ...)</c>.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="index">The index of an instruction that accesses $assertionsDisabled.</param>
    /// <returns></returns>
    static bool IsCondition(JvmCode code, int index) => code.GetRange(index, code.Count) is [{ OpCode: OpCode.GetStatic }, { OpCode: OpCode.Ifne }, ..] && code.GetIncomingBranchCount(index + 1) == 0;

    /// <summary>
    /// Gets whether an instruction begins the initialization of the field:
    /// <c>static final boolean $assertionsDisabled = !C.class.desiredAssertionStatus();</c>.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="start">The index of the instruction. The last one of the initialization accesses $assertionsDisabled.</param>
    /// <returns></returns>
    static bool IsInitializer(JvmCode code, int start) =>
        code.GetRange(start, start + InitializerLength) is
        [
            { OpCode: OpCode.Ldc },
            { OpCode: OpCode.InvokeVirtual },
            { OpCode: OpCode.Ifne },
            { Int32Constant: 1 },
            { OpCode: OpCode.Goto },
            { Int32Constant: 0 },
            { OpCode: OpCode.PutStatic },
        ]
        && !IsEnteredFromElsewhere(code, start);

    /// <summary>
    /// Gets whether other code branches into the initialization of the field. The two branches in it are its own.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="start"></param>
    /// <returns></returns>
    static bool IsEnteredFromElsewhere(JvmCode code, int start)
    {
        var count = 0;
        for (var i = start + 1; i < start + InitializerLength; i++)
            count += code.GetIncomingBranchCount(i);

        return count > 2;
    }

    /// <summary>
    /// Replaces the initialization of the field by instructions that do nothing.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="instructions">The instructions of the new code.</param>
    /// <param name="states"></param>
    /// <param name="start"></param>
    static void RemoveInitializer(JvmCode code, JvmInstruction[] instructions, Span<InstructionState> states, int start)
    {
        for (var i = start; i < start + InitializerLength; i++)
        {
            instructions[i] = JvmInstruction.Create(OpCode.Nop, code[i].Offset);
            LeaveStack(ref states[i], stackTop: 0);

            // its own branches are gone
            if (i > start)
                states[i].MergePointNumber = MergePoint.None;
        }
    }

    /// <summary>
    /// Notes that an instruction leaves the operand stack as it is.
    /// </summary>
    /// <param name="state"></param>
    /// <param name="stackTop">The number of the topmost value on the operand stack before and after the instruction.</param>
    static void LeaveStack(ref InstructionState state, int stackTop)
    {
        state.IncomingStackTop = stackTop;
        state.OutgoingStackTop = stackTop;
        state.ConversionCount = 0;
    }

}
