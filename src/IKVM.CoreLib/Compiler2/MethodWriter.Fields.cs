using IKVM.CoreLib.CodeAnalysis;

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
        if (FindFieldError(instruction, out var field) is { } error)
        {
            EmitError(error);
            return;
        }

        if (_context.IsNil(field))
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

        // if another volatile store follows, the memory barrier after that one is enough
        if (_context.GetFieldAccessKind(field) == FieldAccessKind.VolatileInstruction && IsVolatileStoreNext(index))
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
        if (FindFieldError(instruction, out var field) != null || _context.IsNil(field) || _context.GetFieldAccessKind(field) == FieldAccessKind.Method)
            return false;

        return !_context.IsStatic(field) || _context.IsSameType(_context.GetDeclaringType(field), _currentClass);
    }

    /// <summary>
    /// Gets whether the next instruction that does more than to move values is another store into a volatile field. Nothing can load one before, not even
    /// an exception handler, because nothing up to there can throw.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsVolatileStoreNext(int index)
    {
        var block = _layout.Blocks.GetBlock(index);
        for (var i = index + 1; i < _code.Count && _analysis[i].IsReachable && _layout.Blocks.GetBlock(i) == block; i++)
            if (!_code[i].AffectsOnlyFrame)
                return _code[i].StoresField && IsVolatileAccessThatCannotThrow(i);

        return false;
    }

    /// <summary>
    /// Gets whether an instruction that accesses a field does so with an instruction for a volatile field and can't throw.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsVolatileAccessThatCannotThrow(int index)
    {
        if (CanThrow(index) || _analysis[index].ConversionCount > 0)
            return false;

        return _context.GetFieldAccessKind(GetDirectField(_code[index].Field)) == FieldAccessKind.VolatileInstruction;
    }

}
