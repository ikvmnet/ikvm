using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Fields. The context writes the instructions that load or store one, this file what is around them.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// Writes the access to a field.
    /// </summary>
    /// <param name="index"></param>
    void CompileFieldAccess(int index)
    {
        ref readonly var instruction = ref _code[index];
        if (FindFieldError(instruction) is { } error)
        {
            EmitError(error);
            return;
        }

        if (GetDirectField(instruction.ConstantIndex) is not { } field)
        {
            CompileDynamicFieldAccess(instruction);
            return;
        }

        var type = _context.GetFieldType(field);
        if (!instruction.StoresField)
        {
            _context.EmitGet(field, _il);
            EmitConversionFromSignature(_il, type);
            return;
        }

        EmitConversionToSignature(_il, type);

        // if another access to a volatile field follows, a single memory barrier is enough
        if (_context.GetFieldAccessKind(field) == FieldAccessKind.VolatileInstruction && IsVolatileAccessNext(index))
            _context.EmitSetWithoutBarrier(field, _il);
        else
            _context.EmitSet(field, _il);
    }

    /// <summary>
    /// Gets whether an instruction accesses a field that exists, and .NET does it without calling a method or a static initializer. Then only a
    /// missing object can make it throw.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    bool IsSimpleFieldAccess(in JvmInstruction instruction)
    {
        if (GetDirectField(instruction.ConstantIndex) is not { } field || _context.GetFieldAccessKind(field) == FieldAccessKind.Method)
            return false;

        if (_context.IsStatic(field) && !_context.IsSameType(_context.GetDeclaringType(field), _currentClass))
            return false;

        return FindFieldError(instruction) == null;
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
                if (GetDirectField(instruction.ConstantIndex) is not { } field)
                    return false;

                var kind = _context.GetFieldAccessKind(field);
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
