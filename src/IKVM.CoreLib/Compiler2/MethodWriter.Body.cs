using System;
using System.Collections.Generic;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Collections;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// The body of a method: its arguments, the order of its instructions, its try blocks with their handlers, and what a debugger or a stack
/// trace needs.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The lines of the source. There are none if neither a debugger nor a stack trace needs those of the method.
    /// </summary>
    readonly LineNumberLookup _lines = new();

    /// <summary>
    /// The index of the item of the layout that is being written.
    /// </summary>
    int _layoutIndex;

    /// <summary>
    /// The index after the last instruction of the range that is being written. No try block begins or ends between the current instruction and this one.
    /// </summary>
    int _rangeEnd;

    /// <summary>
    /// Gets whether .NET locks another object for a synchronized method than Java, so that the method has to do it itself: a static one locks
    /// the java.lang.Class of its class.
    /// </summary>
    bool LocksClass => _context.IsStatic(_method) && _context.IsSynchronized(_method);

    /// <summary>
    /// Writes the method.
    /// </summary>
    void CompileBody()
    {
        if (_context.EmitsSymbols)
            EmitFirstLine();

        StoreArguments();

        if (LocksClass)
            CompileLocked();
        else
            CompileItems();

        EndScopes(0);

        if (_hasReturnLabel)
            EmitSharedReturn();

        // The generator leaves every block with a branch to the place after it. That is never reached, but there has to be an instruction.
        var needsBranchTarget = !_hasReturnLabel && (LocksClass || _layout.Items[_layout.Items.Length - 1].Kind == LayoutItemKind.TryEnd);

        // The generators of .NET and of ikvmc compute the size of the stack from what is pushed, and forget the exception that a catch handler only
        // drops. With ldnull they count one value.
        var needsStackSize = _dropsUnmappedException && !PushesValue();

        if (needsBranchTarget || needsStackSize)
        {
            _il.Emit(ILOpCode.Ldnull);
            _il.Emit(ILOpCode.Throw);
        }
    }

    /// <summary>
    /// Gets whether one of the instructions that have been written pushes a value, so that every generator computes a stack size of at least 1.
    /// </summary>
    /// <returns></returns>
    bool PushesValue()
    {
        // the last instructions of a fault handler, which load and throw the exception, belong to no range, because an endfinally replaces them
        foreach (var item in _layout.Items)
            if (item.Kind == LayoutItemKind.Instructions)
                for (var i = item.Start; i < item.End; i++)
                    if (_analysis[i].IsReachable && PushesValue(i))
                        return true;

        return false;
    }

    /// <summary>
    /// Gets whether the CIL of an instruction pushes a value. The load of an object whose constructor hasn't been called yet doesn't.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool PushesValue(int index)
    {
        if (_code[index].LoadsLocal)
            return _analysis.GetOutgoingStack(index).Top.Type.IsOnEvaluationStack;

        // a null that is only stored may not be written at all (IsUselessNull)
        if (_code[index].OpCode == OpCode.AconstNull)
            return _code[index + 1].OpCode != OpCode.Astore;

        return _code[index].OpCode is OpCode.Ldc or OpCode.GetStatic;
    }

    #region Arguments

    /// <summary>
    /// For each argument whether it has to be converted before the code can work with it.
    /// </summary>
    readonly ArrayBuilder<bool> _areArgumentsConverted = new();

    /// <summary>
    /// Finds the arguments that have to be converted before the code can work with them.
    /// </summary>
    void FindConvertedArguments()
    {
        var parameterCount = _context.GetParameterCount(_method);
        _areArgumentsConverted.Clear();
        _areArgumentsConverted.AddDefault(FirstParameterIndex + parameterCount);

        // in the methods of a ghost interface, "this" is the address of a value with the object in it
        if (!_context.IsStatic(_method))
            _areArgumentsConverted[0] = _context.IsGhost(_currentClass);

        for (var i = 0; i < parameterCount; i++)
        {
            var type = _context.GetParameterType(_method, i);
            _areArgumentsConverted[FirstParameterIndex + i] = _context.IsUnloadable(type) || NeedsConversionFromSignature(type);
        }
    }

    /// <summary>
    /// Gets whether the values of a CIL variable stay in an argument. They do if it is a parameter that needn't be converted.
    /// </summary>
    /// <param name="variable"></param>
    /// <param name="argumentIndex"></param>
    /// <returns></returns>
    bool IsArgument(CilVariable variable, out int argumentIndex)
    {
        argumentIndex = _analysis.GetVariable(variable).ArgumentIndex;
        return argumentIndex != CilVariableInfo<TJvmType>.NoArgument && !_areArgumentsConverted[argumentIndex];
    }

    /// <summary>
    /// Gets the index of the argument for the first parameter. In an instance method "this" comes before it.
    /// </summary>
    int FirstParameterIndex => _context.IsStatic(_method) ? 0 : 1;

    /// <summary>
    /// Stores the arguments that can't stay where they are, if the code uses them.
    /// </summary>
    void StoreArguments()
    {
        for (var i = 0; i < _areArgumentsConverted.Count; i++)
        {
            var variable = CilVariable.FromParameter(i);
            if (_analysis.GetLoadCount(variable) == 0 || IsArgument(variable, out _))
                continue;

            _il.EmitLdarg(i);
            ConvertParameter(i);
            EmitStore(variable);
        }
    }

    /// <summary>
    /// Writes the conversion of an argument of the method to the form that Java code works with.
    /// </summary>
    /// <param name="index">The index of the argument. "This" is the first one.</param>
    void ConvertParameter(int index)
    {
        if (index < FirstParameterIndex)
        {
            if (_context.IsGhost(_currentClass))
                _il.Emit(ILOpCode.Ldfld, _context.GetGhostRefField(_currentClass));

            return;
        }

        // the class loader of the caller may have found another class with the name of one that can't be loaded here
        var type = _context.GetParameterType(_method, index - FirstParameterIndex);
        if (_context.IsUnloadable(type))
            EmitDynamicCast(_il, type);
        else
            _context.EmitConvSignatureTypeToStackType(type, _il);
    }

    #endregion

    #region Layout

    /// <summary>
    /// Writes the instructions of a static synchronized method.
    /// </summary>
    void CompileLocked()
    {
        _context.EmitClassLiteral(_currentClass, _il);
        _il.Emit(ILOpCode.Dup);
        var lockedClass = GetLocal(new(VariableOriginKind.LockedClass), VerificationType<TJvmType>.Top);
        _il.Emit(ILOpCode.Stloc, lockedClass);
        EmitCall(HelperMethod.MonitorEnter);

        _il.BeginExceptionBlock();
        CompileItems();
        _il.BeginFinallyBlock();
        _il.Emit(ILOpCode.Ldloc, lockedClass);
        EmitCall(HelperMethod.MonitorExit);
        _il.Emit(ILOpCode.Endfinally);
        _il.EndExceptionBlock();
    }

    /// <summary>
    /// Writes the instructions in the order of the layout, with the borders of the try blocks.
    /// </summary>
    void CompileItems()
    {
        for (_layoutIndex = 0; _layoutIndex < _layout.Items.Length; _layoutIndex++)
        {
            var item = _layout.Items[_layoutIndex];
            switch (item.Kind)
            {
                case LayoutItemKind.Instructions:
                    CompileInstructions(item.Start, item.End);
                    break;
                case LayoutItemKind.TryBegin:
                    MarkInstruction(item.Start);
                    _il.BeginExceptionBlock();
                    break;
                case LayoutItemKind.Catch:
                    CompileCatch(item.Start, item.CatchType);
                    break;
                case LayoutItemKind.FaultBegin or LayoutItemKind.FinallyBegin:
                    BeginFaultHandler(item);
                    break;
                case LayoutItemKind.FaultExit:
                    EndFaultHandler(item.Start);
                    break;
                case LayoutItemKind.TryEnd:
                    _il.EndExceptionBlock();
                    break;
                default:
                    throw new InvalidOperationException();
            }
        }
    }

    /// <summary>
    /// Writes a range of instructions that no try block begins or ends in.
    /// </summary>
    /// <param name="start"></param>
    /// <param name="end"></param>
    void CompileInstructions(int start, int end)
    {
        _rangeEnd = end;
        for (var i = start; i < end;)
        {
            // something else than the instruction before leads here
            if (i == start || IsMergePoint(i))
                EnterInstruction(i);
            else
                EmitSymbols(_code[i].Offset);

            i += CompileNext(i);

            // what comes next is entered like the target of a branch, so the values on the stack have to be where it expects them
            if ((i == end || IsMergePoint(i)) && _code[i - 1].CanFallThrough)
                FallThroughTo(i);

            // skip what is never executed
            while (i < end && !_analysis[i].IsReachable)
                i++;
        }
    }

    /// <summary>
    /// Gets whether several control flow paths lead to an instruction.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool IsMergePoint(int index) => _analysis[index].MergePointNumber != MergePoint.None && index != _removedMergePointIndex;

    /// <summary>
    /// Writes an instruction, or several that .NET can execute as one.
    /// </summary>
    /// <param name="index"></param>
    /// <returns>How many instructions have been written.</returns>
    int CompileNext(int index)
    {
        // a finally handler releases the lock instead of this instruction and the monitorexit after it
        if (_layout.IsRemovedRelease(index))
            return 2;

        // the value has never come here
        if (IsStackValueDropped(index))
            return 1;

        // the variable has this null already, or nobody needs it
        if (IsUselessNull(index))
            return 2;

        if (BeginsPattern(_code[index].OpCode) && TryCombine(index, FindCombineEnd(index)) is > 0 and var count)
            return count;

        CompileInstruction(index);
        return 1;
    }

    #endregion

    #region Exception handlers

    /// <summary>
    /// Writes a catch handler. It only stores the exception for the handler of the Java code, which is ordinary code elsewhere, and leaves the
    /// try block.
    /// </summary>
    /// <param name="handler">The index of the first instruction of the handler.</param>
    /// <param name="catchType">The constant for the class of exceptions, or nil if all are caught.</param>
    void CompileCatch(int handler, ClassConstantHandle catchType)
    {
        var type = catchType.IsNil ? _context.TypeOfJavaLangThrowable : _context.GetClass(catchType);
        var isDropped = IsStackValueDropped(handler);
        BeginCatchBlock(type, isDropped);
        if (isDropped)
            _il.Emit(ILOpCode.Pop);
        else
            EmitStore(_analysis.GetStackValues(_analysis.GetMergePoint(handler))[0].Variable);

        _il.Emit(ILOpCode.Leave, GetLabel(handler));
    }

    /// <summary>
    /// Begins a fault or finally handler. Its instructions follow.
    /// </summary>
    /// <param name="item"></param>
    void BeginFaultHandler(LayoutItem item)
    {
        ClearLabels(item.Start, item.End);

        // if the Java code hasn't stored the exception, it is the only value on the stack, and .NET doesn't give it to the handler
        _omittedExceptionCount = _analysis.GetIncomingStack(item.Start).Count;

        if (item.Kind == LayoutItemKind.FinallyBegin)
            _il.BeginFinallyBlock();
        else
            _il.BeginFaultBlock();
    }

    /// <summary>
    /// Writes the end of a fault or finally handler. .NET throws the exception again.
    /// </summary>
    /// <param name="index">The index of the instruction with which the Java code does it.</param>
    void EndFaultHandler(int index)
    {
        EnterInstruction(index);
        KeepThisAlive(index);
        _il.Emit(ILOpCode.Endfinally);
        _omittedExceptionCount = 0;
    }

    #endregion

    #region Lines

    /// <summary>
    /// Finds out whether the lines of the method are needed, and prepares <see cref="_lines"/>.
    /// </summary>
    void PrepareLines()
    {
        // if nothing can throw, no stack trace ever contains one of the lines
        var needsLines = _context.EmitsSymbols || _context.EmitsStackTraceInfo && CanThrow();
        _lines.Begin(needsLines ? _context.GetLineNumberTable(_method) : LineNumberTable.Empty);
    }

    /// <summary>
    /// Gets whether an instruction of the method can throw an exception, so that a stack trace may contain one of its lines.
    /// </summary>
    /// <returns></returns>
    bool CanThrow()
    {
        for (var i = 0; i < _code.Count; i++)
            if (_analysis[i].IsReachable && CanThrow(i))
                return true;

        return false;
    }

    /// <summary>
    /// Gets whether an instruction can throw an exception.
    /// </summary>
    /// <param name="index"></param>
    /// <returns></returns>
    bool CanThrow(int index)
    {
        ref readonly var instruction = ref _code[index];
        return instruction.OpCode switch
        {
            OpCode.Ldc => !instruction.IsNumericConstant && !IsString(instruction),
            OpCode.GetField => !IsThis(_analysis.GetIncomingStack(index)[0]) || !IsSimpleFieldAccess(instruction),
            OpCode.PutField => !IsThis(_analysis.GetIncomingStack(index)[1]) || !IsSimpleFieldAccess(instruction),
            OpCode.GetStatic or OpCode.PutStatic => !IsSimpleFieldAccess(instruction),
            _ when instruction.IsBranch || instruction.IsSwitch || instruction.IsReturn => false,
            _ => !instruction.AffectsOnlyFrame,
        };
    }

    /// <summary>
    /// Writes the first line of the method. Visual Studio can only step into a method if its first instruction has a line, and the method may
    /// begin with something that the Java code doesn't contain.
    /// </summary>
    void EmitFirstLine()
    {
        // if the first instruction has no line, it gets that of the next one which has
        _lines.MoveTo(default);
        while (_lines.Line == -1 && _lines.HasNext)
            _lines.MoveTo(_lines.EndOffset);

        if (_lines.Line != -1)
            _il.SetLineNumber(_lines.Line);
    }

    /// <summary>
    /// Writes which variables are in scope at an instruction, and which line it belongs to. The line comes last: a debugger stops there, and shows the
    /// variables that are in scope at that place.
    /// </summary>
    /// <param name="offset">The bytecode offset of the instruction.</param>
    void EmitSymbols(BytecodeOffset offset)
    {
        EmitScopes(offset);
        EmitLine(offset);
    }

    /// <summary>
    /// Writes which line an instruction belongs to, if it is another one than before.
    /// </summary>
    /// <param name="offset">The bytecode offset of the instruction.</param>
    void EmitLine(BytecodeOffset offset)
    {
        if (_lines.MoveTo(offset))
            _il.SetLineNumber(_lines.Line);
    }

    #endregion

    #region Scopes

    /// <summary>
    /// The scopes that are written, in the order in which they begin. An outer one comes before those in it.
    /// </summary>
    readonly List<LocalVariableScope> _scopes = [];

    /// <summary>
    /// The scopes that the current instruction is in, the outer ones first.
    /// </summary>
    readonly List<LocalVariableScope> _currentScopes = [];

    /// <summary>
    /// The scopes whose blocks have begun and haven't ended yet, the outer ones first.
    /// </summary>
    readonly List<LocalVariableScope> _openScopes = [];

    /// <summary>
    /// The bytecode offsets from which on and up to which <see cref="_currentScopes"/> stays the same, because no scope begins or ends between them.
    /// </summary>
    (BytecodeOffset Start, BytecodeOffset End) _unchangedScopes;

    /// <summary>
    /// Finds the scopes that have to be written. A variable that nothing is stored in needs none, and neither does a parameter that stays an argument,
    /// because its name is in the signature.
    /// </summary>
    void PrepareScopes()
    {
        _unchangedScopes = default;
        _openScopes.Clear();
        _scopes.Clear();
        foreach (var scope in _analysis.Scopes)
            if (scope.Variable != CilVariable.None && !IsArgument(scope.Variable, out _))
                _scopes.Add(scope);
    }

    /// <summary>
    /// Sets <see cref="_currentScopes"/> to those that an instruction is in, and finds out up to where they are the same.
    /// </summary>
    /// <param name="offset">The bytecode offset of the instruction.</param>
    void FindCurrentScopes(BytecodeOffset offset)
    {
        _currentScopes.Clear();
        var end = int.MaxValue;
        foreach (var scope in _scopes)
        {
            // they are in the order in which they begin
            if (scope.StartOffset > offset)
            {
                end = Math.Min(end, scope.StartOffset.Value);
                break;
            }

            if (scope.EndOffset > offset)
            {
                end = Math.Min(end, scope.EndOffset.Value);
                _currentScopes.Add(scope);
            }
        }

        _unchangedScopes = (offset, new(end));
    }

    /// <summary>
    /// Ends the scope blocks that an instruction isn't in, and begins the others.
    /// </summary>
    /// <param name="offset">The bytecode offset of the instruction.</param>
    void EmitScopes(BytecodeOffset offset)
    {
        if (_scopes.Count == 0 || offset >= _unchangedScopes.Start && offset < _unchangedScopes.End)
            return;

        // Scope blocks have to be nested. The ranges in the class file needn't be, so sometimes a block ends and begins again at the same place.
        FindCurrentScopes(offset);
        var common = 0;
        while (common < _openScopes.Count && common < _currentScopes.Count && _openScopes[common] == _currentScopes[common])
            common++;

        EndScopes(common);
        for (var i = common; i < _currentScopes.Count; i++)
        {
            _il.BeginScope();
            _il.SetLocalName(GetLocal(_currentScopes[i].Variable), _context.GetUtf8(_currentScopes[i].Name));
            _openScopes.Add(_currentScopes[i]);
        }
    }

    /// <summary>
    /// Ends the inner scope blocks until only a number of them is left.
    /// </summary>
    /// <param name="count"></param>
    void EndScopes(int count)
    {
        for (var i = _openScopes.Count; i > count; i--)
            _il.EndScope();

        _openScopes.RemoveRange(count, _openScopes.Count - count);
    }

    #endregion

}
