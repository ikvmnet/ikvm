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
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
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
    /// The first instruction of the range that is being written. No try block begins or ends between it and the current one.
    /// </summary>
    int _rangeStart;

    /// <summary>
    /// The index after the last instruction of the range.
    /// </summary>
    int _rangeEnd;

    /// <summary>
    /// Gets whether .NET locks another object for a synchronized method than Java, so that the method has to do it itself: a static one locks
    /// the java.lang.Class of its class.
    /// </summary>
    bool LocksClass => _classSystem.IsStatic(_method) && _classSystem.IsSynchronized(_method);

    /// <summary>
    /// Writes the method.
    /// </summary>
    void CompileBody()
    {
        if (_options.EmitsSymbols)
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
        var needsBranchTarget = !_hasReturnLabel && (LocksClass || _layout.Items[_layout.Items.Count - 1].Kind == LayoutItemKind.TryEnd);

        // The generators of .NET 8 and of ikvmc compute the size of the stack from what is pushed, and forget the exception that a catch handler
        // only drops. With ldnull they count one value.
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
            return _variables.IsOnEvaluationStack(_analysis.GetOutgoingStack(index).Top.Type);

        return _code[index].OpCode is OpCode.AconstNull or OpCode.Ldc or OpCode.GetStatic;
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
        _areArgumentsConverted.Clear();
        _areArgumentsConverted.AddDefault(FirstParameterIndex + _parameterTypes.Length);

        // in the methods of a ghost interface, "this" is the address of a value with the object in it
        if (!_classSystem.IsStatic(_method))
            _areArgumentsConverted[0] = _system.IsGhost(_currentClass);

        for (var i = 0; i < _parameterTypes.Length; i++)
            _areArgumentsConverted[FirstParameterIndex + i] = _system.IsUnloadable(_parameterTypes[i]) || NeedsConversionFromSignature(_parameterTypes[i]);
    }

    /// <summary>
    /// Gets whether the values of a CIL variable stay in an argument. They do if it is a parameter that needn't be converted.
    /// </summary>
    /// <param name="variable"></param>
    /// <param name="argumentIndex"></param>
    /// <returns></returns>
    bool IsArgument(CilVariable variable, out int argumentIndex) => _variables.IsParameter(variable, out argumentIndex) && !_areArgumentsConverted[argumentIndex];

    /// <summary>
    /// Gets the index of the argument for the first parameter. In an instance method "this" comes before it.
    /// </summary>
    int FirstParameterIndex => _classSystem.IsStatic(_method) ? 0 : 1;

    /// <summary>
    /// Stores the arguments that can't stay where they are, if the code uses them.
    /// </summary>
    void StoreArguments()
    {
        for (var i = 0; i < _areArgumentsConverted.Count; i++)
        {
            var variable = CilVariable.FromParameter(i);
            if (_variables.GetLoadCount(variable) == 0 || IsArgument(variable, out _))
                continue;

            _il.EmitLdarg(i);
            ConvertParameter(i);
            EmitStore(variable);
        }
    }

    /// <summary>
    /// Writes what brings an argument of the method into the form that Java code works with.
    /// </summary>
    /// <param name="index">The index of the argument. "This" is the first one.</param>
    void ConvertParameter(int index)
    {
        if (index < FirstParameterIndex)
        {
            if (_system.IsGhost(_currentClass))
                _il.Emit(ILOpCode.Ldfld, _system.GetGhostRefField(_currentClass));

            return;
        }

        // the class loader of the caller may have found another class with the name of one that can't be loaded here
        var type = _parameterTypes[index - FirstParameterIndex];
        if (_system.IsUnloadable(type))
            EmitDynamicCast(_il, type);
        else
            _system.EmitConvSignatureTypeToStackType(type, _il);
    }

    #endregion

    #region Layout

    /// <summary>
    /// Writes the instructions of a static synchronized method.
    /// </summary>
    void CompileLocked()
    {
        _system.EmitClassLiteral(_currentClass, _il);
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
        for (_layoutIndex = 0; _layoutIndex < _layout.Items.Count; _layoutIndex++)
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
        (_rangeStart, _rangeEnd) = (start, end);
        var combineEnd = start;
        for (var i = start; i < end;)
        {
            // something else than the instruction before leads here
            if (i == start || IsMergePoint(i))
                EnterInstruction(i);

            // the instructions that may be combined have all been written
            if (i >= combineEnd)
                combineEnd = FindCombineEnd(i, end);

            var offset = _code[i].Offset;
            EmitLine(offset);
            EmitScopes(offset);
            i += CompileNext(i, combineEnd);

            // what comes next is entered like the target of a branch, so the values on the stack have to be where it expects them
            if (_code[i - 1].CanFallThrough && (i == end || IsMergePoint(i)))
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
    bool IsMergePoint(int index) => _analysis[index].MergePoint != null && index != _removedMergePoint;

    /// <summary>
    /// Finds the end of the instructions that may be combined with one: nothing leads between them, and none of them has operands which have
    /// to be converted first.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="end"></param>
    /// <returns></returns>
    int FindCombineEnd(int index, int end)
    {
        var next = index + 1;
        while (next < end && _analysis[next].MergePoint == null && _analysis[next].ConversionCount == 0)
            next++;

        return next;
    }

    /// <summary>
    /// Writes an instruction, or several that .NET can execute as one.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="combineEnd">The index after the last instruction that may be combined with this one.</param>
    /// <returns>How many instructions have been written.</returns>
    int CompileNext(int index, int combineEnd)
    {
        // a finally handler releases the lock instead of this instruction and the monitorexit after it
        if (_layout.RemovedReleases.Contains(index))
            return 2;

        // the value has never come here
        if (IsStackValueDropped(index))
            return 1;

        // if one of the instructions throws, the stack trace must have its line
        var end = Math.Min(index + MaxPatternLength, combineEnd);
        while (end > index + 1 && _code[end - 1].Offset >= _lines.EndOffset)
            end--;

        if (TryCombine(index, end) is > 0 and var count)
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
    /// <param name="catchType">The index of the constant for the class of exceptions, or 0 if all are caught.</param>
    void CompileCatch(int handler, int catchType)
    {
        var type = catchType == 0 ? _system.TypeOfJavaLangThrowable : _classFile.GetConstantPoolClassType(catchType);
        var isDropped = IsStackValueDropped(handler);
        BeginCatchBlock(type, isDropped);
        if (isDropped)
            _il.Emit(ILOpCode.Pop);
        else
            EmitStore(_analysis.GetStack(_analysis[handler].MergePoint!)[0].Variable);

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
        EmitLine(_code[index].Offset);
        EmitScopes(_code[index].Offset);
        KeepThisAlive(index);
        _il.Emit(ILOpCode.Endfinally);
        _omittedExceptionCount = 0;
    }

    #endregion

    #region Lines

    /// <summary>
    /// Finds out whether the lines of the method are needed, and prepares <see cref="_lines"/>.
    /// </summary>
    void ResetLines()
    {
        // if nothing can throw, no stack trace ever contains one of the lines
        var needsLines = _options.EmitsSymbols || _options.EmitsStackTraceInfo && CanThrow();
        _lines.Begin(needsLines ? _classSystem.GetLineNumberTable(_method) : LineNumberTable.Empty);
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
    /// The variables of the source, or <c>null</c> if there is no debugger that shows them.
    /// </summary>
    LocalVariableScopes<TJvmVerifierSystem, TJvmType>? _namedVariables;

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
    /// Gives the CIL variables names, if there is a debugger that shows them.
    /// </summary>
    void NameVariables() => _namedVariables = _options.EmitsSymbols && _classSystem.GetLocalVariableTable(_method) is { Count: > 0 } table ? new(_analysis, _variables, table, _classSystem.IsStatic(_method)) : null;

    /// <summary>
    /// Finds the scopes that have to be written. A variable that nothing is stored in needs none, and neither does a parameter that stays an argument,
    /// because its name is in the signature.
    /// </summary>
    void ResetScopes()
    {
        _openScopes.Clear();
        _scopes.Clear();
        if (_namedVariables == null)
            return;

        foreach (var scope in _namedVariables.Scopes)
            if (scope.Variable != CilVariable.None && !IsArgument(scope.Variable, out _))
                _scopes.Add(scope);
    }

    /// <summary>
    /// Sets <see cref="_currentScopes"/> to those that an instruction is in.
    /// </summary>
    /// <param name="offset">The bytecode offset of the instruction.</param>
    void FindCurrentScopes(BytecodeOffset offset)
    {
        _currentScopes.Clear();
        for (var i = 0; i < _scopes.Count && _scopes[i].StartOffset <= offset; i++)
            if (_scopes[i].Contains(offset))
                _currentScopes.Add(_scopes[i]);
    }

    /// <summary>
    /// Ends the scope blocks that an instruction isn't in, and begins the others.
    /// </summary>
    /// <param name="offset">The bytecode offset of the instruction.</param>
    void EmitScopes(BytecodeOffset offset)
    {
        if (_scopes.Count == 0)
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
            _il.SetLocalName(GetLocal(_currentScopes[i].Variable), _classFile.GetConstantPoolUtf8String(new((ushort)_currentScopes[i].NameConstant)));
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
