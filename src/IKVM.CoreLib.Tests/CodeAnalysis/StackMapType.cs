using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// A type in a stack map frame (JVMS 4.7.4).
/// </summary>
/// <param name="Kind"></param>
/// <param name="ClassName">The class of an object.</param>
/// <param name="Instruction">The label of the instruction new, for an object whose constructor hasn't been called yet.</param>
readonly record struct StackMapType(VerificationTypeInfoKind Kind, string? ClassName = null, LabelHandle Instruction = default)
{

    /// <summary>
    /// Gets the type of a local variable that can't be used.
    /// </summary>
    public static StackMapType Top => new(VerificationTypeInfoKind.Top);

    /// <summary>
    /// Gets the type of an int, and of everything smaller.
    /// </summary>
    public static StackMapType Int => new(VerificationTypeInfoKind.Integer);

    /// <summary>
    /// Gets the type of a float.
    /// </summary>
    public static StackMapType Float => new(VerificationTypeInfoKind.Float);

    /// <summary>
    /// Gets the type of a long.
    /// </summary>
    public static StackMapType Long => new(VerificationTypeInfoKind.Long);

    /// <summary>
    /// Gets the type of a double.
    /// </summary>
    public static StackMapType Double => new(VerificationTypeInfoKind.Double);

    /// <summary>
    /// Gets the type of the null reference.
    /// </summary>
    public static StackMapType Null => new(VerificationTypeInfoKind.Null);

    /// <summary>
    /// Gets the type of "this" in a constructor that hasn't called another one yet.
    /// </summary>
    public static StackMapType UninitializedThis => new(VerificationTypeInfoKind.UninitializedThis);

    /// <summary>
    /// Gets the type of the objects of a class.
    /// </summary>
    /// <param name="className">The name with slashes, or the descriptor of an array.</param>
    public static implicit operator StackMapType(string className) => new(VerificationTypeInfoKind.Object, className);

    /// <summary>
    /// Gets the type of an object that an instruction new has created.
    /// </summary>
    /// <param name="instruction">The label of the instruction.</param>
    public static implicit operator StackMapType(LabelHandle instruction) => new(VerificationTypeInfoKind.Uninitialized, Instruction: instruction);

    /// <summary>
    /// Appends the type to the bytes of a frame.
    /// </summary>
    /// <param name="writeUInt8"></param>
    /// <param name="writeUInt16"></param>
    /// <param name="code">The code with the labels.</param>
    /// <param name="constants"></param>
    public void Write(Action<int> writeUInt8, Action<int> writeUInt16, CodeBuilder code, ConstantBuilder constants)
    {
        writeUInt8((int)Kind);
        if (ClassName != null)
            writeUInt16(constants.GetOrAddClass(ClassName).Slot);
        else if (Kind == VerificationTypeInfoKind.Uninitialized)
            writeUInt16(code.GetLabelOffset(Instruction));
    }

}
