using System.Reflection;
using System.Reflection.Metadata;

#if IMPORTER
using IKVM.Reflection.Emit;
#else
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

/// <summary>
/// Finds the opcodes of the reflection library for those of System.Reflection.Metadata, which code without a reflection library uses.
/// </summary>
static class OpCodeTable
{

    /// <summary>
    /// The number of opcodes that one byte can stand for. Those of two bytes, which all begin with 0xFE, come after them in the table.
    /// </summary>
    const int OneByteCount = byte.MaxValue + 1;

    static readonly OpCode[] s_opCodes = CreateTable();

    /// <summary>
    /// Gets the opcode of the reflection library.
    /// </summary>
    /// <param name="opCode"></param>
    /// <returns></returns>
    public static OpCode Get(ILOpCode opCode) => s_opCodes[GetIndex((ushort)opCode)];

    /// <summary>
    /// Gets the place of an opcode in the table.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    static int GetIndex(ushort value) => value <= byte.MaxValue ? value : OneByteCount + (value & byte.MaxValue);

    /// <summary>
    /// Creates the table from the fields of the class that the reflection library has for its opcodes.
    /// </summary>
    /// <returns></returns>
    static OpCode[] CreateTable()
    {
        var table = new OpCode[2 * OneByteCount];
        foreach (var field in typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static))
            if (field.GetValue(null) is OpCode opCode)
                table[GetIndex((ushort)opCode.Value)] = opCode;

        return table;
    }

}
