using System.Runtime.InteropServices;

#if IMPORTER
using IKVM.Reflection.Emit;
#else
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

/// <summary>
/// Receives the instructions that a <see cref="CodeEmitter{TClrType, TClrField, TClrMethod}"/> buffered, when it replays
/// them. The members are those of an <see cref="ILGenerator"/>.
/// </summary>
/// <remarks>
/// Implement it with a struct, which makes every call of the replay direct. The replay writes some pseudo-instructions as
/// plain instructions: <c>br.s -2</c> after every exception block, a <c>nop</c> after every sequence point,
/// <c>ldnull; pop</c> to prevent a tail call, <c>leave.s 0</c> to empty the stack, and a <c>call</c> for memory barriers and
/// monitors.
/// </remarks>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
/// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
internal interface ICodeSink<TClrType, TClrField, TClrMethod>
    where TClrType : notnull
    where TClrField : class
    where TClrMethod : class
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
    void Emit(OpCode opcode, TClrType type);

    /// <summary>
    /// Writes an instruction whose operand is a method or a constructor.
    /// </summary>
    void Emit(OpCode opcode, TClrMethod method);

    /// <summary>
    /// Writes an instruction whose operand is a field.
    /// </summary>
    void Emit(OpCode opcode, TClrField field);

    /// <summary>
    /// Writes an instruction whose operand is a local.
    /// </summary>
    /// <remarks>
    /// A local can reach this member without <see cref="DeclareLocal(CodeEmitterLocal{TClrType})"/>: a temporary local is
    /// declared by its first use, which is also the order in which an <see cref="ILGenerator"/> numbers locals.
    /// </remarks>
    void Emit(OpCode opcode, CodeEmitterLocal<TClrType> local);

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
    void EmitCalli(OpCode opcode, CallingConvention unmanagedCallConv, TClrType returnType, TClrType[] parameterTypes);

    /// <summary>
    /// Declares a local at the position where it was declared on the emitter.
    /// </summary>
    void DeclareLocal(CodeEmitterLocal<TClrType> local);

    /// <summary>
    /// Names a declared local in the innermost open scope, or in the whole method if no scope was begun yet. A sink that
    /// keeps no symbols ignores it.
    /// </summary>
    void SetLocalSymInfo(CodeEmitterLocal<TClrType> local, string name);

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
    void BeginCatchBlock(TClrType exceptionType);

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
