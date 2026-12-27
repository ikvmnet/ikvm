using System;
using System.Runtime.InteropServices;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

/// <summary>
/// Receives the instructions that a <see cref="CodeEmitter"/> buffered, when
/// <see cref="CodeEmitter.DoEmit{TSink}(ref TSink)"/> replays them. The members are those of an <see cref="ILGenerator"/>.
/// </summary>
/// <remarks>
/// Implement it with a struct, which makes every call of the replay direct. The replay writes some pseudo-instructions as
/// plain instructions: <c>br.s -2</c> after every exception block, a <c>nop</c> after every sequence point,
/// <c>ldnull; pop</c> to prevent a tail call, <c>leave.s 0</c> to empty the stack, and a <c>call</c> for memory barriers and
/// monitors.
/// </remarks>
internal interface ICodeSink
{

    /// <summary>
    /// Gets the offset of the next instruction, which the line number table records. A sink that does not encode
    /// instructions may count them instead, and the line number table then counts in that unit.
    /// </summary>
    int ILOffset { get; }

    /// <summary>
    /// Writes an instruction with no operand.
    /// </summary>
    void Emit(OpCode opcode);

    /// <summary>
    /// Writes an instruction with a byte operand.
    /// </summary>
    void Emit(OpCode opcode, byte arg);

    /// <summary>
    /// Writes an instruction with a signed byte operand.
    /// </summary>
    void Emit(OpCode opcode, sbyte arg);

    /// <summary>
    /// Writes an instruction with a 16-bit operand.
    /// </summary>
    void Emit(OpCode opcode, short arg);

    /// <summary>
    /// Writes an instruction with a 32-bit operand.
    /// </summary>
    void Emit(OpCode opcode, int arg);

    /// <summary>
    /// Writes an instruction with a 64-bit operand.
    /// </summary>
    void Emit(OpCode opcode, long arg);

    /// <summary>
    /// Writes an instruction with a single-precision operand.
    /// </summary>
    void Emit(OpCode opcode, float arg);

    /// <summary>
    /// Writes an instruction with a double-precision operand.
    /// </summary>
    void Emit(OpCode opcode, double arg);

    /// <summary>
    /// Writes an instruction with a string operand.
    /// </summary>
    void Emit(OpCode opcode, string arg);

    /// <summary>
    /// Writes an instruction whose operand is a type.
    /// </summary>
    void Emit(OpCode opcode, Type type);

    /// <summary>
    /// Writes an instruction whose operand is a method or a constructor.
    /// </summary>
    void Emit(OpCode opcode, MethodBase method);

    /// <summary>
    /// Writes an instruction whose operand is a field.
    /// </summary>
    void Emit(OpCode opcode, FieldInfo field);

    /// <summary>
    /// Writes an instruction whose operand is a local.
    /// </summary>
    /// <remarks>
    /// A local can reach this member without <see cref="DeclareLocal(CodeEmitterLocal)"/>: a temporary local is
    /// declared by its first use, which is also the order in which an <see cref="ILGenerator"/> numbers locals.
    /// </remarks>
    void Emit(OpCode opcode, CodeEmitterLocal local);

    /// <summary>
    /// Writes a branch to a label.
    /// </summary>
    void Emit(OpCode opcode, CodeEmitterLabel label);

    /// <summary>
    /// Writes a switch over labels.
    /// </summary>
    void Emit(OpCode opcode, CodeEmitterLabel[] labels);

    /// <summary>
    /// Writes a call through a pointer to an unmanaged function.
    /// </summary>
    void EmitCalli(OpCode opcode, CallingConvention unmanagedCallConv, Type returnType, Type[] parameterTypes);

    /// <summary>
    /// Declares a local at the position where it was declared on the emitter.
    /// </summary>
    void DeclareLocal(CodeEmitterLocal local);

    /// <summary>
    /// Marks the position of a label.
    /// </summary>
    void MarkLabel(CodeEmitterLabel label);

    /// <summary>
    /// Begins a lexical scope.
    /// </summary>
    void BeginScope();

    /// <summary>
    /// Ends a lexical scope.
    /// </summary>
    void EndScope();

    /// <summary>
    /// Marks a sequence point for a source line. A sink that keeps no symbols ignores it.
    /// </summary>
    void MarkSequencePoint(int line);

    /// <summary>
    /// Begins an exception block.
    /// </summary>
    void BeginExceptionBlock();

    /// <summary>
    /// Begins a catch block for exceptions of the given type.
    /// </summary>
    void BeginCatchBlock(Type exceptionType);

    /// <summary>
    /// Begins a fault block.
    /// </summary>
    void BeginFaultBlock();

    /// <summary>
    /// Begins a finally block.
    /// </summary>
    void BeginFinallyBlock();

    /// <summary>
    /// Ends an exception block.
    /// </summary>
    void EndExceptionBlock();

}
