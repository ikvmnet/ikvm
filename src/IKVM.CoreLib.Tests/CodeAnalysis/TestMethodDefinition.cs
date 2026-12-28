using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// A method that a test adds to a class file.
/// </summary>
/// <param name="Flags"></param>
/// <param name="Name"></param>
/// <param name="Descriptor"></param>
/// <param name="WriteCode">Writes the instructions, and what else belongs to the code.</param>
/// <param name="MaxStack"></param>
/// <param name="MaxLocals"></param>
sealed record class TestMethodDefinition(AccessFlag Flags, string Name, string Descriptor, Action<CodeBuilder, MethodTables> WriteCode, int MaxStack = TestMethodDefinition.DefaultSize, int MaxLocals = TestMethodDefinition.DefaultSize)
{

    /// <summary>
    /// The size of the operand stack and the number of local variables, if a test doesn't care.
    /// </summary>
    public const int DefaultSize = 10;

}
