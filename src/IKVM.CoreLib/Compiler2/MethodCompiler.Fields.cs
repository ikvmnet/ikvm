using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Fields. The type system writes the instructions that load or store one, this file what is around them.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// Gets whether an instruction stores a value.
    /// </summary>
    /// <param name="opCode"></param>
    /// <returns></returns>
    static bool IsStore(OpCode opCode) => opCode is OpCode.PutField or OpCode.PutStatic;

    /// <summary>
    /// Writes the access to a field.
    /// </summary>
    /// <param name="index"></param>
    void CompileFieldAccess(int index)
    {
        ref readonly var instruction = ref _code[index];
        var constant = _classFile.GetFieldref((ushort)instruction.ConstantIndex);
        if (FindError(constant, instruction.OpCode) is { } error)
        {
            EmitError(error);
            return;
        }

        if (IsBoundDynamically(constant))
        {
            CompileDynamicFieldAccess(constant, instruction);
            return;
        }

        var field = constant.GetField()!;
        var type = _system.GetFieldType(field);
        if (!IsStore(instruction.OpCode))
        {
            _system.EmitGet(field, _il);
            EmitConversionFromSignature(_il, type);
            return;
        }

        EmitConversionToSignature(_il, type);

        // if another access to a volatile field follows, a single memory barrier is enough
        if (_system.GetFieldAccessKind(field) == FieldAccessKind.VolatileInstruction && IsVolatileAccessNext(index))
            _system.EmitSetWithoutBarrier(field, _il);
        else
            _system.EmitSet(field, _il);
    }

    /// <summary>
    /// Gets whether an instruction accesses a field that exists, and .NET does it without calling a method or a static initializer. Then only a
    /// missing object can make it throw.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    bool IsSimpleFieldAccess(in JvmInstruction instruction)
    {
        var constant = _classFile.GetFieldref((ushort)instruction.ConstantIndex);
        if (IsBoundDynamically(constant) || _system.GetFieldAccessKind(constant.GetField()!) == FieldAccessKind.Method)
            return false;

        var field = constant.GetField()!;
        if (_system.IsStatic(field) && !_system.IsSameType(_system.GetDeclaringType(field), _currentClass))
            return false;

        return FindError(constant, instruction.OpCode) == null;
    }

    /// <summary>
    /// Gets whether the next thing that other threads can see is another access to a volatile field.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsVolatileAccessNext(int index)
    {
        var block = _layout.Blocks.GetBlock(index);
        for (var i = index + 1; i < _code.Count && _analysis[i].IsReachable && _layout.Blocks.GetBlock(i) == block; i++)
        {
            ref readonly var instruction = ref _code[i];
            if (instruction.AccessesField)
            {
                var constant = _classFile.GetFieldref((ushort)instruction.ConstantIndex);
                if (IsBoundDynamically(constant))
                    return false;

                var kind = _system.GetFieldAccessKind(constant.GetField()!);
                if (kind != FieldAccessKind.Instruction)
                    return kind == FieldAccessKind.VolatileInstruction;
            }
            else if (!instruction.AffectsOnlyFrame && !instruction.AccessesArray)
            {
                return false;
            }
        }

        return false;
    }

}
