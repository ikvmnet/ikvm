using System;
using System.Collections.Generic;
using System.Reflection.Metadata;

using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Switches: a few keys are compared one after the other, many consecutive ones get a jump table, and others are divided into halves until
/// one of the two is possible.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The highest number of keys that are compared one after the other.
    /// </summary>
    const int MaxComparisons = 3;

    /// <summary>
    /// The targets of the current switch that a single branch can't lead to, and the labels of the code after the switch that branches there.
    /// </summary>
    readonly List<(int Target, TLabel Label)> _indirectTargets = [];

    /// <summary>
    /// Writes a switch.
    /// </summary>
    /// <param name="index"></param>
    void CompileSwitch(int index)
    {
        ref readonly var instruction = ref _code[index];
        var cases = _code.GetSwitchCases(instruction);

        // it isn't worth finding out whether one of the targets is further up
        KeepThisAlive(index);

        _indirectTargets.Clear();
        var defaultLabel = GetSwitchLabel(index, _code.GetDefaultTarget(instruction));
        if (cases.IsEmpty)
        {
            _il.Emit(ILOpCode.Pop);
            _il.Emit(ILOpCode.Br, defaultLabel);
        }
        else if (cases.Length > MaxComparisons && IsDense(cases))
        {
            CompileJumpTable(index, cases, defaultLabel);
        }
        else
        {
            var value = _variables.AddWithValue(new(VariableOriginKind.OperandStack, _analysis.GetOutgoingStack(index).Count), _types.Int);
            EmitStore(value);
            CompileCases(index, cases, defaultLabel, value);
        }

        foreach (var (target, label) in _indirectTargets)
        {
            _il.MarkLabel(label);
            Branch(index, target, canFallThrough: false);
        }
    }

    /// <summary>
    /// Gets the label for a target of a switch.
    /// </summary>
    /// <param name="index">The index of the switch.</param>
    /// <param name="target"></param>
    /// <returns></returns>
    TLabel GetSwitchLabel(int index, int target)
    {
        if (IsDirect(index, target))
            return GetLabel(target);

        foreach (var (indirectTarget, label) in _indirectTargets)
            if (indirectTarget == target)
                return label;

        _indirectTargets.Add((target, _il.DefineLabel()));
        return _indirectTargets[_indirectTargets.Count - 1].Label;
    }

    /// <summary>
    /// Gets whether at least about half of the values between the first and the last key are keys.
    /// </summary>
    /// <param name="cases"></param>
    /// <returns></returns>
    static bool IsDense(ReadOnlySpan<JvmSwitchCase> cases) => (long)cases[cases.Length - 1].Key - cases[0].Key < 2L * cases.Length;

    /// <summary>
    /// Writes the comparisons for a range of the cases.
    /// </summary>
    /// <param name="index">The index of the switch.</param>
    /// <param name="cases"></param>
    /// <param name="defaultLabel"></param>
    /// <param name="value">The CIL variable with the value.</param>
    void CompileCases(int index, ReadOnlySpan<JvmSwitchCase> cases, TLabel defaultLabel, CilVariable value)
    {
        if (cases.Length <= MaxComparisons)
        {
            foreach (var (key, target) in cases)
            {
                EmitLoad(value);
                _il.EmitLdc_I4(key);
                _il.Emit(ILOpCode.Beq, GetSwitchLabel(index, target));
            }

            _il.Emit(ILOpCode.Br, defaultLabel);
            return;
        }

        if (IsDense(cases))
        {
            EmitLoad(value);
            CompileJumpTable(index, cases, defaultLabel);
            return;
        }

        var middle = cases.Length / 2;
        var upperHalf = _il.DefineLabel();
        EmitLoad(value);
        _il.EmitLdc_I4(cases[middle].Key);
        _il.Emit(ILOpCode.Bge, upperHalf);
        CompileCases(index, cases.Slice(0, middle), defaultLabel, value);
        _il.MarkLabel(upperHalf);
        CompileCases(index, cases.Slice(middle), defaultLabel, value);
    }

    /// <summary>
    /// Writes a jump table for a value that is on the stack. In CIL it begins with 0.
    /// </summary>
    /// <param name="index">The index of the switch.</param>
    /// <param name="cases"></param>
    /// <param name="defaultLabel"></param>
    void CompileJumpTable(int index, ReadOnlySpan<JvmSwitchCase> cases, TLabel defaultLabel)
    {
        var firstKey = cases[0].Key;
        if (firstKey != 0)
        {
            _il.EmitLdc_I4(firstKey);
            _il.Emit(ILOpCode.Sub);
        }

        var targets = new TLabel[cases[cases.Length - 1].Key - firstKey + 1];
        targets.AsSpan().Fill(defaultLabel);
        foreach (var (key, target) in cases)
            targets[key - firstKey] = GetSwitchLabel(index, target);

        _il.EmitSwitch(targets);
        _il.Emit(ILOpCode.Br, defaultLabel);
    }

}
