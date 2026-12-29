using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

/// <remarks>
/// The stack map frames, in which a class file since Java 6 declares the types at all merge points.
/// </remarks>
partial class MethodAnalyzer<TContext, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod>
{

    /// <summary>
    /// The local variables in the current stack map frame. The second half of a long or a double has the type top.
    /// </summary>
    readonly ArrayBuilder<StoredValue<TJvmType>> _frameLocals = new();

    /// <summary>
    /// The values on the operand stack in the current stack map frame.
    /// </summary>
    readonly ArrayBuilder<StoredValue<TJvmType>> _frameStack = new();

    /// <summary>
    /// Adds a merge point for each stack map frame of the method (JVMS 4.7.4). A frame only says how it differs from the one before. The first one
    /// follows that at the beginning of the method, which consists of the arguments.
    /// </summary>
    void ReadStackMapTable()
    {
        if (_context.GetStackMapTable(_method) is not { } attribute)
            return;

        BeginFrames();
        var offset = new BytecodeOffset(-1);
        var reader = new ClassFormatReader(attribute);
        for (int count = StackMapTable.ReadU2(ref reader); count > 0; count--)
        {
            // each frame is one further than its offset_delta says, except for the first one
            var frameType = StackMapTable.ReadU1(ref reader);
            offset += 1 + frameType switch
            {
                <= StackMapTable.LastSameFrame => frameType,
                <= StackMapTable.LastSameLocalsOneStackItemFrame => frameType - StackMapTable.FirstSameLocalsOneStackItemFrame,
                < StackMapTable.SameLocalsOneStackItemFrameExtended => throw StackMapTable.CreateFormatException(new(Math.Max(offset.Value, 0)), "reserved frame type"),
                _ => StackMapTable.ReadU2(ref reader),
            };

            // a frame of any other type has the same local variables as the one before, and nothing on the stack
            _frameStack.Clear();
            switch (frameType)
            {
                case >= StackMapTable.FirstSameLocalsOneStackItemFrame and <= StackMapTable.SameLocalsOneStackItemFrameExtended:
                    AddFrameStackValue(ref reader, offset);
                    break;
                case > StackMapTable.SameLocalsOneStackItemFrameExtended and <= StackMapTable.LastChopFrame:
                    for (var i = StackMapTable.SameFrameExtended - frameType; i > 0; i--)
                        RemoveLastFrameLocal(offset);

                    break;
                case > StackMapTable.SameFrameExtended and <= StackMapTable.LastAppendFrame:
                    for (var i = frameType - StackMapTable.SameFrameExtended; i > 0; i--)
                        AddFrameLocal(ref reader, offset);

                    break;
                case StackMapTable.FullFrame:
                    _frameLocals.Clear();
                    for (int i = StackMapTable.ReadU2(ref reader); i > 0; i--)
                        AddFrameLocal(ref reader, offset);

                    for (int i = StackMapTable.ReadU2(ref reader); i > 0; i--)
                        AddFrameStackValue(ref reader, offset);

                    break;
            }

            AddFrame(offset);
        }

        if (reader.Remaining > 0)
            throw StackMapTable.CreateFormatException("wrong attribute size");
    }

    /// <summary>
    /// Sets the frame to the beginning of the method, where the local variables hold the arguments.
    /// </summary>
    void BeginFrames()
    {
        _frameLocals.Clear();
        if (!_context.IsStatic(_method))
            AddFrameLocal(HasUninitializedThis ? _types.UninitializedThis : _types.CurrentClass);

        for (var i = 0; i < _context.GetParameterCount(_method); i++)
            AddFrameLocal(_types.ToComputationalType(_types.GetVerificationType(_context.GetParameterType(_method, i))));
    }

    /// <summary>
    /// Adds the next type in the attribute as a local variable of the frame.
    /// </summary>
    /// <param name="reader"></param>
    /// <param name="offset">The bytecode offset of the frame.</param>
    void AddFrameLocal(ref ClassFormatReader reader, BytecodeOffset offset)
    {
        var type = ReadVerificationType(ref reader, offset);
        if (_frameLocals.Count + type.Size > _maxLocals)
            throw StackMapTable.CreateFormatException(offset, "too many locals", isOutdated: true);

        AddFrameLocal(type);
        _hasStoredUninitialized |= type.IsUninitialized;
    }

    /// <summary>
    /// Adds a local variable to the frame. A long or a double takes two of them.
    /// </summary>
    /// <param name="type"></param>
    void AddFrameLocal(in VerificationType<TJvmType> type) => _frameLocals.AddDefault(type.Size)[0].Type = type;

    /// <summary>
    /// Removes the last local variable from the frame.
    /// </summary>
    /// <param name="offset">The bytecode offset of the frame.</param>
    void RemoveLastFrameLocal(BytecodeOffset offset)
    {
        if (_frameLocals.Count == 0)
            throw StackMapTable.CreateFormatException(offset, "chop_frame removes more locals than there are", isOutdated: true);

        _frameLocals.RemoveLast(_frameLocals.Count > 1 ? _frameLocals[_frameLocals.Count - 2].Type.Size : 1);
    }

    /// <summary>
    /// Adds the next type in the attribute as a value on the operand stack of the frame.
    /// </summary>
    /// <param name="reader"></param>
    /// <param name="offset">The bytecode offset of the frame.</param>
    void AddFrameStackValue(ref ClassFormatReader reader, BytecodeOffset offset)
    {
        // an int counts as a boolean until a value arrives that isn't one
        var type = ReadVerificationType(ref reader, offset);
        _frameStack.Add(new(type.IsInt ? _types.Boolean : type, CilVariable.None));
    }

    /// <summary>
    /// Adds a merge point for the frame.
    /// </summary>
    /// <param name="offset">The bytecode offset of the frame.</param>
    void AddFrame(BytecodeOffset offset)
    {
        var depth = 0;
        var hasTop = false;
        foreach (ref readonly var value in _frameStack.AsSpan())
        {
            depth += value.Type.Size;
            hasTop |= value.Type.IsTop;
        }

        if (depth > _maxStack)
            throw StackMapTable.CreateFormatException(offset, "too many stack items", isOutdated: true);

        var index = _code.FindInstruction(offset);
        if (index < 0)
            throw new BytecodeVerificationException(offset, "StackMapTable error: bad offset");

        ref var mergePoint = ref AddMergePoint(index, isDeclared: true);
        if (!_mergePoints.TryAddValues(ref mergePoint, _frameLocals.Count, _frameStack.Count))
            throw new BytecodeVerificationException(offset, "Too many local variables at too many branch targets");

        _frameLocals.AsSpan().CopyTo(_mergePoints.GetLocals(mergePoint));
        _frameStack.AsSpan().CopyTo(_mergePoints.GetStackValues(mergePoint));

        // as in HotSpot, a value on the operand stack doesn't say that no other constructor has been called yet
        mergePoint.IsThisUninitialized = ContainsUninitializedThis(_frameLocals.AsSpan());
        mergePoint.IsUnreachable = !_context.IsConstructor(_method) && (mergePoint.IsThisUninitialized || ContainsUninitializedThis(_frameStack.AsSpan()));
        mergePoint.HasUnusableStackValue = hasTop;
    }

    /// <summary>
    /// Gets whether one of the values of a frame is an uninitialized "this".
    /// </summary>
    /// <param name="values">The local variables or the values on the operand stack.</param>
    /// <returns></returns>
    static bool ContainsUninitializedThis(ReadOnlySpan<StoredValue<TJvmType>> values)
    {
        foreach (ref readonly var value in values)
            if (value.Type.Kind == JvmTypeKind.UninitializedThis)
                return true;

        return false;
    }

    /// <summary>
    /// Reads a type of a frame (verification_type_info).
    /// </summary>
    /// <param name="reader"></param>
    /// <param name="offset">The bytecode offset of the frame.</param>
    /// <returns></returns>
    VerificationType<TJvmType> ReadVerificationType(ref ClassFormatReader reader, BytecodeOffset offset) => (VerificationTypeInfoKind)StackMapTable.ReadU1(ref reader) switch
    {
        VerificationTypeInfoKind.Top => VerificationType<TJvmType>.Top,
        VerificationTypeInfoKind.Integer => _types.Int,
        VerificationTypeInfoKind.Float => _types.Float,
        VerificationTypeInfoKind.Long => _types.Long,
        VerificationTypeInfoKind.Double => _types.Double,
        VerificationTypeInfoKind.Null => _types.Null,
        VerificationTypeInfoKind.UninitializedThis => _types.UninitializedThis,
        VerificationTypeInfoKind.Object => _types.GetVerificationType(GetFrameClass(StackMapTable.ReadU2(ref reader), offset)),
        VerificationTypeInfoKind.Uninitialized => GetUninitializedType(new(StackMapTable.ReadU2(ref reader))),
        _ => throw StackMapTable.CreateFormatException(offset, "bad verification type"),
    };

    /// <summary>
    /// Gets the class that a frame names.
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <param name="offset">The bytecode offset of the frame.</param>
    /// <returns></returns>
    TJvmType GetFrameClass(int constantIndex, BytecodeOffset offset)
    {
        var constant = _context.GetConstant(constantIndex);
        if (constant.Kind != ConstantKind.Class)
            throw StackMapTable.CreateFormatException(offset, "bad class index");

        return _context.GetClass((ClassConstantHandle)constant);
    }

    /// <summary>
    /// Gets the type of an object that an instruction new has created.
    /// </summary>
    /// <param name="offset">The bytecode offset of the instruction.</param>
    /// <returns></returns>
    VerificationType<TJvmType> GetUninitializedType(BytecodeOffset offset)
    {
        var index = _code.FindInstruction(offset);
        if (index < 0 || _code[index].OpCode != OpCode.New)
            throw StackMapTable.CreateFormatException(offset, "bad offset for Uninitialized", isOutdated: true);

        return _types.GetUninitialized(index);
    }

}
