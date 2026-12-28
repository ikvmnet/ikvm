using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Collections;

namespace IKVM.CoreLib.CodeAnalysis;

partial class BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// Adds the merge points of a method whose types the class file declares in the <see cref="StackMapTable"/> attribute.
    /// </summary>
    /// <remarks>
    /// Most frames only say how they differ from the frame before.
    /// </remarks>
    sealed class StackMapTableReader : IDisposable
    {

        readonly BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> _verifier;
        readonly VerificationTypeSystem<TJvmVerifierSystem, TJvmType> _types;

        /// <summary>
        /// The types of the local variables in the current frame. The second half of a long or a double has the type top.
        /// </summary>
        readonly ArrayBuilder<VerificationType<TJvmType>> _locals = new();

        /// <summary>
        /// The types of the values on the stack in the current frame.
        /// </summary>
        readonly ArrayBuilder<VerificationType<TJvmType>> _stack = new();

        /// <summary>
        /// The bytecode offset of the current frame. It is -1 before the first one, because each frame is one further than its offset_delta says,
        /// except for the first one.
        /// </summary>
        int _offset;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="verifier"></param>
        public StackMapTableReader(BytecodeVerifier<TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> verifier)
        {
            _verifier = verifier;
            _types = verifier.Types;
        }

        /// <summary>
        /// Adds a merge point to the analysis for each frame of the method.
        /// </summary>
        /// <exception cref="MalformedAttributeException"></exception>
        /// <exception cref="BytecodeVerificationException"></exception>
        public void Read()
        {
            if (_verifier._method.StackMapTable is not { } bytes)
                return;

            // the first frame follows the one at the beginning of the method, which consists of the arguments
            _verifier._state.SetToMethodEntry();
            _offset = -1;
            SetLocals(_verifier._state.UsedLocals);

            foreach (var frame in StackMapTable.Decode(bytes))
            {
                ReadFrame(frame);
                AddMergePoint();
            }
        }

        /// <summary>
        /// Sets the local variables to those at the beginning of the method.
        /// </summary>
        /// <param name="types">The types of the local variables up to the last one that has a value.</param>
        void SetLocals(ReadOnlySpan<VerificationType<TJvmType>> types)
        {
            _locals.Clear();
            types.CopyTo(_locals.AddDefault(types.Length));

            // the last one can be the first half of a long or a double
            if (types.Length > 0)
                _locals.AddDefault(_types.GetSize(types[types.Length - 1]) - 1);
        }

        /// <summary>
        /// Changes the types to those that a frame declares.
        /// </summary>
        /// <param name="frame"></param>
        void ReadFrame(in StackMapFrame frame)
        {
            _stack.Clear();
            switch (frame.FrameType)
            {
                case <= StackMapTable.LastSameFrame:
                    AdvanceTo(frame.FrameType);
                    break;
                case <= StackMapTable.LastSameLocalsOneStackItemFrame:
                    AdvanceTo(frame.FrameType - StackMapTable.LastSameFrame - 1);
                    AddStackItem(frame.AsSameLocalsOneStackMap().Stack);
                    break;
                case StackMapTable.SameLocalsOneStackItemFrameExtended:
                    var sameLocalsFrame = frame.AsSameLocalsOneExtendedStackMap();
                    AdvanceTo(sameLocalsFrame.OffsetDelta);
                    AddStackItem(sameLocalsFrame.Stack);
                    break;
                case <= StackMapTable.LastChopFrame:
                    AdvanceTo(frame.AsChopStackMap().OffsetDelta);
                    for (var i = StackMapTable.SameFrameExtended - frame.FrameType; i > 0; i--)
                        RemoveLastLocal();

                    break;
                case StackMapTable.SameFrameExtended:
                    AdvanceTo(frame.AsSameExtendedStackMap().OffsetDelta);
                    break;
                case <= StackMapTable.LastAppendFrame:
                    var appendFrame = frame.AsAppendStackMap();
                    AdvanceTo(appendFrame.OffsetDelta);
                    foreach (var local in appendFrame.Locals)
                        AddLocal(GetType(local));

                    break;
                case StackMapTable.FullFrame:
                    var fullFrame = frame.AsFullStackMap();
                    AdvanceTo(fullFrame.OffsetDelta);
                    _locals.Clear();
                    foreach (var local in fullFrame.Locals)
                        AddLocal(GetType(local));

                    foreach (var item in fullFrame.Stack)
                        AddStackItem(item);

                    break;
            }
        }

        /// <summary>
        /// Goes on to the instruction that a frame belongs to.
        /// </summary>
        /// <param name="offsetDelta"></param>
        void AdvanceTo(int offsetDelta) => _offset += offsetDelta + 1;

        /// <summary>
        /// Adds a local variable to the current frame.
        /// </summary>
        /// <param name="type"></param>
        void AddLocal(VerificationType<TJvmType> type)
        {
            var size = _types.GetSize(type);
            if (_locals.Count + size > _verifier._method.CodeAttribute.MaxLocals)
                throw StackMapTable.CreateFormatException(_offset, "too many locals", isOutdated: true);

            _locals.AddDefault(size)[0] = type;
            _verifier._state.HasStoredUninitialized |= _types.IsUninitialized(type);
        }

        /// <summary>
        /// Removes the last local variable from the current frame.
        /// </summary>
        void RemoveLastLocal()
        {
            if (_locals.Count == 0)
                throw StackMapTable.CreateFormatException(_offset, "chop_frame removes more locals than there are", isOutdated: true);

            _locals.RemoveLast(_locals.Count > 1 ? _types.GetSize(_locals[_locals.Count - 2]) : 1);
        }

        /// <summary>
        /// Adds a value on the stack to the current frame.
        /// </summary>
        /// <param name="item"></param>
        void AddStackItem(in VerificationTypeInfo item)
        {
            // an int counts as a boolean until a value arrives that isn't one
            var type = GetType(item);
            _stack.Add(_types.IsInt(type) ? _types.Boolean : type);
        }

        /// <summary>
        /// Adds a merge point with the types of the current frame.
        /// </summary>
        void AddMergePoint()
        {
            int depth = 0;
            var hasTop = false;
            foreach (var type in _stack.AsSpan())
            {
                depth += _types.GetSize(type);
                hasTop |= _types.IsTop(type);
            }

            if (depth > _verifier._method.CodeAttribute.MaxStack)
                throw StackMapTable.CreateFormatException(_offset, "too many stack items", isOutdated: true);

            var index = _verifier._code.FindInstruction(_offset);
            if (index < 0)
                throw new BytecodeVerificationException(_offset, "StackMapTable error: bad offset");

            var analysis = _verifier._analysis;
            var mergePoint = analysis.AddMergePoint(index, isDeclared: true);
            if (!analysis.TryAddTypes(mergePoint, _locals.Count, _stack.Count))
                throw new BytecodeVerificationException(_offset, "Too many local variables at too many branch targets");

            _locals.AsSpan().CopyTo(analysis.GetLocals(mergePoint));
            _stack.AsSpan().CopyTo(analysis.GetStack(mergePoint));

            // as in HotSpot, a value on the operand stack doesn't say that no other constructor has been called yet
            mergePoint.IsThisUninitialized = HasUninitializedThis(_locals.AsSpan());
            mergePoint.IsUnreachable = !_verifier._method.IsConstructor && (mergePoint.IsThisUninitialized || HasUninitializedThis(_stack.AsSpan()));
            mergePoint.HasUnusableStackValue = hasTop;
        }

        /// <summary>
        /// Gets whether one of the values of a frame is an uninitialized "this".
        /// </summary>
        /// <param name="types">The types of the local variables or of the values on the operand stack.</param>
        /// <returns></returns>
        bool HasUninitializedThis(ReadOnlySpan<VerificationType<TJvmType>> types)
        {
            foreach (var type in types)
                if (_types.GetKind(type) == JvmTypeKind.UninitializedThis)
                    return true;

            return false;
        }

        /// <summary>
        /// Gets the type that an entry of a frame stands for.
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        VerificationType<TJvmType> GetType(in VerificationTypeInfo type) => type.Kind switch
        {
            VerificationTypeInfoKind.Top => VerificationType<TJvmType>.Top,
            VerificationTypeInfoKind.Integer => _types.Int,
            VerificationTypeInfoKind.Float => _types.Float,
            VerificationTypeInfoKind.Long => _types.Long,
            VerificationTypeInfoKind.Double => _types.Double,
            VerificationTypeInfoKind.Null => _types.Null,
            VerificationTypeInfoKind.UninitializedThis => _types.UninitializedThis,
            VerificationTypeInfoKind.Object => new(GetClass(type.AsObject().Class.Slot)),
            _ => GetUninitializedType(type.AsUninitialized().Offset),
        };

        /// <summary>
        /// Gets the class that a frame names.
        /// </summary>
        /// <param name="constantIndex"></param>
        /// <returns></returns>
        TJvmType GetClass(int constantIndex)
        {
            if (_verifier._constantPool.GetKind(constantIndex) != ConstantKind.Class)
                throw StackMapTable.CreateFormatException(_offset, "bad class index");

            return _verifier._classFile.GetConstantPoolClassType(constantIndex);
        }

        /// <summary>
        /// Gets the type of an object that an instruction new has created.
        /// </summary>
        /// <param name="offset">The bytecode offset of the instruction.</param>
        /// <returns></returns>
        VerificationType<TJvmType> GetUninitializedType(int offset)
        {
            var code = _verifier._code;
            var index = code.FindInstruction(offset);
            if (index < 0 || code[index].OpCode != OpCode.New)
                throw StackMapTable.CreateFormatException(offset, "bad offset for Uninitialized", isOutdated: true);

            return _types.GetUninitialized(index);
        }

        /// <summary>
        /// Returns the rented arrays to the pool. The object can still be used.
        /// </summary>
        public void Dispose()
        {
            _locals.Dispose();
            _stack.Dispose();
        }

    }

}
