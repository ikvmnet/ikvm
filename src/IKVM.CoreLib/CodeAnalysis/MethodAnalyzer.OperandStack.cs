using System;
using System.Collections.Generic;

using IKVM.ByteCode;

namespace IKVM.CoreLib.CodeAnalysis;

/// <remarks>
/// The operand stack: pushing and popping values, and which of them an instruction accepts.
/// </remarks>
partial class MethodAnalyzer<TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod>
{

    /// <summary>
    /// The values that <see cref="ReplaceOnStack"/> or <see cref="RearrangeStack"/> takes from the stack and has to push again. The topmost one comes
    /// first.
    /// </summary>
    readonly List<OperandStackEntry<TJvmType>> _taken = [];

    /// <summary>
    /// Pushes the value that the instruction makes.
    /// </summary>
    /// <param name="type"></param>
    void Push(in VerificationType<TJvmType> type) => Push(type, _index);

    /// <summary>
    /// Pushes a value.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="producer">See <see cref="OperandStackEntry{TJvmType}.Producer"/>.</param>
    void Push(in VerificationType<TJvmType> type, int producer)
    {
        ref readonly var below = ref _stackEntries[_stackTop];
        var depth = below.Depth + type.Size;
        if (depth > _maxStack)
            throw CreateException("Operand stack overflow");

        _stackEntries.Add(new(type, producer, _stackTop, below.Count + 1, depth));
        _stackTop = _stackEntries.Count - 1;
    }

    /// <summary>
    /// Pops a value and returns its type.
    /// </summary>
    /// <returns></returns>
    VerificationType<TJvmType> Pop()
    {
        if (_stackTop == 0)
            throw CreateException("Operand stack underflow");

        ref readonly var entry = ref _stackEntries[_stackTop];
        _stackTop = entry.Below;
        return entry.Type;
    }

    /// <summary>
    /// Pops a value and throws if it isn't what the instruction needs.
    /// </summary>
    /// <param name="kind"></param>
    /// <returns></returns>
    VerificationType<TJvmType> Pop(OperandKind kind)
    {
        var type = Pop();
        if (!IsOperandOfKind(type, kind))
            throw CreateException($"Bad type on operand stack: expected {GetDisplayName(kind)}, found {GetDisplayName(type)}");

        return type;
    }

    /// <summary>
    /// Gets a value on the stack.
    /// </summary>
    /// <param name="index">How many other values are above it.</param>
    /// <returns></returns>
    ref readonly OperandStackEntry<TJvmType> Peek(int index = 0)
    {
        if (index >= _stackEntries[_stackTop].Count)
            throw CreateException("Operand stack underflow");

        var number = _stackTop;
        for (; index > 0; index--)
            number = _stackEntries[number].Below;

        return ref _stackEntries[number];
    }

    /// <summary>
    /// Replaces the type of all values on the stack that have it.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="replacement"></param>
    void ReplaceOnStack(in VerificationType<TJvmType> type, in VerificationType<TJvmType> replacement)
    {
        // everything down to the deepest value with the type has to be pushed again
        var deepest = 0;
        _taken.Clear();
        for (var number = _stackTop; number != 0; number = _stackEntries[number].Below)
        {
            _taken.Add(_stackEntries[number]);
            if (_types.IsSame(_stackEntries[number].Type, type))
                deepest = _taken.Count;
        }

        for (var i = 0; i < deepest; i++)
            _stackTop = _stackEntries[_stackTop].Below;

        for (var i = deepest - 1; i >= 0; i--)
            if (_types.IsSame(_taken[i].Type, type))
                Push(replacement);
            else
                Push(_taken[i].Type, _taken[i].Producer);
    }

    /// <summary>
    /// Verifies an instruction that only rearranges the values on the stack, such as dup_x1.
    /// </summary>
    /// <param name="opCode"></param>
    void RearrangeStack(OpCode opCode)
    {
        // this throws if the stack is empty
        Peek();

        // a value that can't be used, or one that isn't there, has no size
        Span<int> sizes = stackalloc int[StackManagementForm.MaxValueCount];
        _taken.Clear();
        for (var number = _stackTop; number != 0 && _taken.Count < sizes.Length; number = _stackEntries[number].Below)
        {
            ref readonly var entry = ref _stackEntries[number];
            sizes[_taken.Count] = entry.Type.IsTop ? 0 : entry.Type.Size;
            _taken.Add(entry);
        }

        if (StackManagementForm.Find(opCode, sizes) is not { } form)
            throw CreateException("Bad type on operand stack: a value that can't be used, or half of a long or double");

        for (var i = 0; i < form.Popped.Length; i++)
            Pop();

        foreach (var index in form.Pushed)
            Push(_taken[index].Type, _taken[index].Producer);
    }

    #region Kinds of operands

    /// <summary>
    /// Gets whether an instruction that needs a kind of operand can work with a value.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="kind"></param>
    /// <returns></returns>
    bool IsOperandOfKind(in VerificationType<TJvmType> type, OperandKind kind) => kind switch
    {
        OperandKind.Int => type.IsInt,
        OperandKind.Long => type.Kind == JvmTypeKind.Long,
        OperandKind.Float => type.Kind == JvmTypeKind.Float,
        OperandKind.Double => type.Kind == JvmTypeKind.Double,
        OperandKind.Object => type.IsObjectOrNull,
        _ => type.Kind == JvmTypeKind.Null || IsArrayOfKind(_types.GetComponentKind(type), kind),
    };

    /// <summary>
    /// Gets whether an instruction that needs a kind of array can work with one that has certain components.
    /// </summary>
    /// <param name="componentKind"></param>
    /// <param name="kind"></param>
    /// <returns></returns>
    static bool IsArrayOfKind(ArrayComponentKind componentKind, OperandKind kind) => kind switch
    {
        OperandKind.IntArray => componentKind == ArrayComponentKind.Int,
        OperandKind.LongArray => componentKind == ArrayComponentKind.Long,
        OperandKind.FloatArray => componentKind == ArrayComponentKind.Float,
        OperandKind.DoubleArray => componentKind == ArrayComponentKind.Double,
        OperandKind.ByteOrBooleanArray => componentKind is ArrayComponentKind.Byte or ArrayComponentKind.Boolean,
        OperandKind.CharArray => componentKind == ArrayComponentKind.Char,
        OperandKind.ShortArray => componentKind == ArrayComponentKind.Short,
        OperandKind.ReferenceArray => componentKind == ArrayComponentKind.Reference,
        _ => componentKind != ArrayComponentKind.None,
    };

    /// <summary>
    /// Gets how an error message names a kind of operand.
    /// </summary>
    /// <param name="kind"></param>
    /// <returns></returns>
    static string GetDisplayName(OperandKind kind) => kind switch
    {
        OperandKind.Int => "int",
        OperandKind.Long => "long",
        OperandKind.Float => "float",
        OperandKind.Double => "double",
        OperandKind.Object => "an object",
        OperandKind.IntArray => "int[]",
        OperandKind.LongArray => "long[]",
        OperandKind.FloatArray => "float[]",
        OperandKind.DoubleArray => "double[]",
        OperandKind.ByteOrBooleanArray => "byte[] or boolean[]",
        OperandKind.CharArray => "char[]",
        OperandKind.ShortArray => "short[]",
        OperandKind.ReferenceArray => "an array of objects",
        _ => "an array",
    };

    #endregion

}
