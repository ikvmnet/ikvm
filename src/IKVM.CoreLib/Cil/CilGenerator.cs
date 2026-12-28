using System.Reflection.Emit;
using System.Reflection.Metadata;

namespace IKVM.CoreLib.Cil;

/// <summary>
/// Writes the CIL of a method, one instruction after the other. The abstract members are those of
/// <see cref="ILGenerator"/>, the others write several instructions that belong together.
/// </summary>
/// <remarks>
/// <para>
/// A derived class passes the instructions on to a real generator, which creates the labels and the local variables. So the types of these are
/// type parameters, like those of the .NET types and members.
/// </para>
/// <para>
/// This class has no state and changes nothing that has been written. What isn't wanted must not be written at all.
/// </para>
/// </remarks>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
/// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
/// <typeparam name="TLabel">The label of a place in the code that a branch leads to.</typeparam>
/// <typeparam name="TLocal">A local variable of the method.</typeparam>
abstract class CilGenerator<TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    #region Labels and local variables

    /// <summary>
    /// Creates a label that has no place yet.
    /// </summary>
    /// <returns></returns>
    public abstract TLabel DefineLabel();

    /// <summary>
    /// Gives a label its place before the next instruction.
    /// </summary>
    /// <param name="label"></param>
    public abstract void MarkLabel(TLabel label);

    /// <summary>
    /// Declares a local variable.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public abstract TLocal DeclareLocal(TClrType type);

    /// <summary>
    /// Gets whether two types are the same, so that one local variable can hold the values of both.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    public abstract bool IsSameType(TClrType first, TClrType second);

    #endregion

    #region Instructions

    /// <summary>
    /// Writes an instruction without an operand.
    /// </summary>
    /// <param name="opCode"></param>
    public abstract void Emit(ILOpCode opCode);

    /// <summary>
    /// Writes an instruction that refers to a type.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="type"></param>
    public abstract void Emit(ILOpCode opCode, TClrType type);

    /// <summary>
    /// Writes an instruction that refers to a field.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="field"></param>
    public abstract void Emit(ILOpCode opCode, TClrField field);

    /// <summary>
    /// Writes an instruction that refers to a method or a constructor.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="method"></param>
    public abstract void Emit(ILOpCode opCode, TClrMethod method);

    /// <summary>
    /// Writes a branch.
    /// </summary>
    /// <param name="opCode">The long form, because the distance isn't known yet.</param>
    /// <param name="target"></param>
    public abstract void Emit(ILOpCode opCode, TLabel target);

    /// <summary>
    /// Writes an instruction that loads or stores a local variable, or loads its address.
    /// </summary>
    /// <param name="opCode">The general form, such as ldloc.</param>
    /// <param name="local"></param>
    public abstract void Emit(ILOpCode opCode, TLocal local);

    /// <summary>
    /// Writes a switch.
    /// </summary>
    /// <param name="targets">Where to go on for 0, for 1, and so on.</param>
    public abstract void EmitSwitch(TLabel[] targets);

    /// <summary>
    /// Writes a leave outside of any block. It empties the stack and goes on with the next instruction.
    /// </summary>
    public abstract void EmitClearStack();

    /// <summary>
    /// Writes the load of a string.
    /// </summary>
    /// <param name="value"></param>
    public abstract void EmitLdstr(string value);

    /// <summary>
    /// Writes the load of an int.
    /// </summary>
    /// <param name="value"></param>
    public abstract void EmitLdc_I4(int value);

    /// <summary>
    /// Writes the load of a long.
    /// </summary>
    /// <param name="value"></param>
    public abstract void EmitLdc_I8(long value);

    /// <summary>
    /// Writes the load of a float.
    /// </summary>
    /// <param name="value"></param>
    public abstract void EmitLdc_R4(float value);

    /// <summary>
    /// Writes the load of a double.
    /// </summary>
    /// <param name="value"></param>
    public abstract void EmitLdc_R8(double value);

    /// <summary>
    /// Writes the load of an argument.
    /// </summary>
    /// <param name="index">The number of the argument. In an instance method "this" is the first one.</param>
    public abstract void EmitLdarg(int index);

    /// <summary>
    /// Writes the store of a value in an argument.
    /// </summary>
    /// <param name="index"></param>
    public abstract void EmitStarg(int index);

    #endregion

    #region Exception handling

    /// <summary>
    /// Begins a try block.
    /// </summary>
    public abstract void BeginExceptionBlock();

    /// <summary>
    /// Ends a try block and begins its catch handler, which has the exception on the stack.
    /// </summary>
    /// <param name="exceptionType"></param>
    public abstract void BeginCatchBlock(TClrType exceptionType);

    /// <summary>
    /// Ends a try block and begins its fault handler, which is only executed if an exception is thrown.
    /// </summary>
    public abstract void BeginFaultBlock();

    /// <summary>
    /// Ends a try block and begins its finally handler.
    /// </summary>
    public abstract void BeginFinallyBlock();

    /// <summary>
    /// Ends the handler of a try block.
    /// </summary>
    public abstract void EndExceptionBlock();

    #endregion

    #region Debugging information

    /// <summary>
    /// Sets the line of the source that the following instructions come from, or -1 if it is unknown.
    /// </summary>
    /// <param name="line"></param>
    public abstract void SetLineNumber(int line);

    /// <summary>
    /// Begins a scope block, in which a local variable can have a name (ECMA-335 II.15.4.4).
    /// </summary>
    public abstract void BeginScope();

    /// <summary>
    /// Ends the innermost scope block.
    /// </summary>
    public abstract void EndScope();

    /// <summary>
    /// Gives a local variable a name in the current scope block.
    /// </summary>
    /// <param name="local"></param>
    /// <param name="name"></param>
    public abstract void SetLocalName(TLocal local, string name);

    #endregion

    #region Java's arithmetic

    /// <summary>
    /// Writes a division of two ints or two longs. The lowest number divided by -1 is the lowest number again in Java (JLS 15.17.2), but
    /// div throws an exception for it.
    /// </summary>
    /// <param name="isInt64">Whether the numbers are longs.</param>
    public void EmitDivide(bool isInt64)
    {
        var otherDivisors = EmitBranchIfNotMinusOne(isInt64);
        Emit(ILOpCode.Pop);
        Emit(ILOpCode.Neg);
        EmitDivision(ILOpCode.Div, otherDivisors);
    }

    /// <summary>
    /// Writes the remainder of a division of two ints or two longs. For the lowest number and -1 it is 0 in Java (JLS 15.17.3), but rem
    /// throws an exception.
    /// </summary>
    /// <param name="isInt64">Whether the numbers are longs.</param>
    public void EmitRemainder(bool isInt64)
    {
        var otherDivisors = EmitBranchIfNotMinusOne(isInt64);
        Emit(ILOpCode.Pop);
        Emit(ILOpCode.Pop);
        EmitLdc_I4(0);
        if (isInt64)
            Emit(ILOpCode.Conv_i8);

        EmitDivision(ILOpCode.Rem, otherDivisors);
    }

    /// <summary>
    /// Writes a branch that is taken if the topmost number, which stays on the stack, isn't -1.
    /// </summary>
    /// <param name="isInt64"></param>
    /// <returns>Where the branch leads to.</returns>
    TLabel EmitBranchIfNotMinusOne(bool isInt64)
    {
        var target = DefineLabel();
        Emit(ILOpCode.Dup);
        EmitLdc_I4(-1);
        if (isInt64)
            Emit(ILOpCode.Conv_i8);

        Emit(ILOpCode.Bne_un, target);
        return target;
    }

    /// <summary>
    /// Writes the instruction of .NET for the other divisors, which the code for -1 skips.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="start">Where the code for the other divisors begins.</param>
    void EmitDivision(ILOpCode opCode, TLabel start)
    {
        var end = DefineLabel();
        Emit(ILOpCode.Br, end);
        MarkLabel(start);
        Emit(opCode);
        MarkLabel(end);
    }

    /// <summary>
    /// Writes a comparison of two numbers that pushes 1 if the first one is greater, -1 if it is less, and 0 if they are equal.
    /// </summary>
    /// <param name="first">The variable with the first number.</param>
    /// <param name="second">The variable with the second number.</param>
    /// <param name="valueForNaN">What is pushed if one of the numbers is a NaN: 1 or -1. For longs it is 0, because they have none.</param>
    public void EmitCompare(TLocal first, TLocal second, int valueForNaN)
    {
        // the unordered instructions also push 1 for a NaN
        Emit(ILOpCode.Ldloc, first);
        Emit(ILOpCode.Ldloc, second);
        Emit(valueForNaN > 0 ? ILOpCode.Cgt_un : ILOpCode.Cgt);
        Emit(ILOpCode.Ldloc, first);
        Emit(ILOpCode.Ldloc, second);
        Emit(valueForNaN < 0 ? ILOpCode.Clt_un : ILOpCode.Clt);
        Emit(ILOpCode.Sub);
    }

    #endregion

}
