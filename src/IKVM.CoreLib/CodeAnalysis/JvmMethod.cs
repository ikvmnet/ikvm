using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// A method of a class file: its code, and what the class file says about the method. The types of its parameters come from the type system.
/// </summary>
/// <param name="CodeAttribute">The Code attribute.</param>
/// <param name="Code">The bytes of the instructions, which have not been decoded yet.</param>
sealed record class JvmMethod(CodeAttribute CodeAttribute, ReadOnlyMemory<byte> Code)
{

    /// <summary>
    /// Gets the version of the class file. Some constraints only apply to certain versions.
    /// </summary>
    public ClassFormatVersion ClassFileVersion { get; init; }

    /// <summary>
    /// Gets whether the method is static.
    /// </summary>
    public bool IsStatic { get; init; }

    /// <summary>
    /// Gets whether the method is a constructor.
    /// </summary>
    public bool IsConstructor { get; init; }

    /// <summary>
    /// Gets whether the method is synchronized.
    /// </summary>
    public bool IsSynchronized { get; init; }

    /// <summary>
    /// Gets the content of the StackMapTable attribute, or null if there is none. It is only decoded by the verifier, because an error in
    /// it only concerns this method and not the whole class.
    /// </summary>
    public ReadOnlyMemory<byte>? StackMapTable { get; init; }

    /// <summary>
    /// Gets the line numbers of the Java source. The table is empty if they aren't needed.
    /// </summary>
    public LineNumberTable LineNumberTable { get; init; } = LineNumberTable.Empty;

    /// <summary>
    /// Gets the local variables of the Java source. The table is empty if no debugger needs them.
    /// </summary>
    public LocalVariableTable LocalVariableTable { get; init; } = LocalVariableTable.Empty;

}
