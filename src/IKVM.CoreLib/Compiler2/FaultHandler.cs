using System;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// An exception handler that Java compilers write for finally and synchronized: it catches every exception, does something, and throws the
/// exception again. .NET has fault handlers for that (ECMA-335 I.12.4.2), which throw it again by themselves.
/// </summary>
/// <param name="Handler">The index of the first instruction of the handler.</param>
/// <param name="Start">The index of the first instruction that has to be executed. The store of the exception is left out.</param>
/// <param name="End">The index after the last athrow.</param>
/// <param name="ExceptionLocal">
/// The local variable that the exception is in meanwhile, or <see cref="OnOperandStack"/>.
/// </param>
readonly record struct FaultHandler(int Handler, int Start, int End, int ExceptionLocal)
{

    /// <summary>
    /// The <see cref="ExceptionLocal"/> of a handler that leaves the exception on the operand stack, as that of Eclipse's compiler for
    /// synchronized does.
    /// </summary>
    public const int OnOperandStack = -1;

    /// <summary>
    /// Gets whether the exception stays on the operand stack while the handler is executed.
    /// </summary>
    public bool KeepsExceptionOnStack => ExceptionLocal == OnOperandStack;

    /// <summary>
    /// Gets how many instructions throw the exception again: the athrow, and the load of the exception if that isn't on the stack.
    /// </summary>
    public int RethrowLength => KeepsExceptionOnStack ? 1 : 2;

    /// <summary>
    /// Gets whether the handler throws the exception again, beginning with an instruction.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="states"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool RethrowsAt(JvmCode code, ReadOnlySpan<InstructionState> states, int index)
    {
        // about code that is never executed, nothing is known
        if (!states[index].IsReachable)
            return false;

        ref readonly var instruction = ref code[index];
        if (!KeepsExceptionOnStack)
            return instruction.OpCode == OpCode.Aload && instruction.LocalIndex == ExceptionLocal;

        // A value that an instruction has popped never comes back: whatever is pushed is a new one, and so is everything on the stack at a merge point.
        // So if the stack is the same as at the beginning of the handler, no instruction has used the exception.
        return instruction.OpCode == OpCode.Athrow && states[index].IncomingStackTop == states[Handler].IncomingStackTop;
    }

    /// <summary>
    /// Gets whether the handler invokes a method or a dynamic call site.
    /// </summary>
    /// <param name="code"></param>
    /// <returns></returns>
    public bool InvokesMethod(JvmCode code)
    {
        foreach (ref readonly var instruction in code.GetRange(Start, End))
            if (instruction.InvokesMethod)
                return true;

        return false;
    }

    /// <summary>
    /// Gets whether an instruction belongs to the handler.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    public bool Contains(int index) => index >= Handler && index < End;

}
