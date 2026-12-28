using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;

using IKVM.CoreLib.Cil;

using Label = System.Reflection.Emit.Label;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Hands the instructions of a method to an <see cref="ILGenerator"/>, and lists them in the words of ILASM.
/// </summary>
/// <param name="il"></param>
sealed class TestCodeGenerator(ILGenerator il) : CilGenerator<Type, FieldInfo, MethodBase, Label, LocalBuilder>
{

    /// <summary>
    /// A line of the listing.
    /// </summary>
    /// <param name="Text">The instruction without its targets, or an empty text for a label.</param>
    /// <param name="Labels">The targets, or the label.</param>
    readonly record struct Line(string Text, Label[] Labels);

    static readonly Dictionary<ushort, OpCode> s_opCodes = typeof(OpCodes).GetFields().Select(i => (OpCode)i.GetValue(null)!).ToDictionary(i => (ushort)i.Value);

    readonly List<Line> _lines = [];
    readonly List<string> _locals = [];

    /// <summary>
    /// Gets the types of the local variables.
    /// </summary>
    public IReadOnlyList<string> Locals => _locals;

    /// <summary>
    /// Lists the instructions. A label that nothing branches to is left out, and the others are numbered in the order in which they appear.
    /// </summary>
    /// <returns></returns>
    public string[] List()
    {
        var used = new HashSet<Label>(_lines.Where(i => i.Text != "").SelectMany(i => i.Labels));
        var numbers = new Dictionary<Label, int>();
        return _lines.Where(i => i.Text != "" || used.Contains(i.Labels[0])).Select(i => i.Text switch
        {
            "" => getName(i.Labels[0]) + ":",
            "switch" => $"switch ({string.Join(", ", i.Labels.Select(getName))})",
            _ when i.Labels.Length > 0 => i.Text + " " + getName(i.Labels[0]),
            _ => i.Text,
        }).ToArray();

        string getName(Label label)
        {
            if (!numbers.TryGetValue(label, out var number))
                numbers[label] = number = numbers.Count;

            return "L" + number;
        }
    }

    /// <summary>
    /// Adds a line to the listing.
    /// </summary>
    /// <param name="text"></param>
    /// <param name="labels"></param>
    void Add(string text, params Label[] labels) => _lines.Add(new(text, labels));

    /// <summary>
    /// Adds an instruction to the listing.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="operand"></param>
    /// <returns>The instruction for the <see cref="ILGenerator"/>.</returns>
    OpCode Add(ILOpCode opCode, string? operand = null)
    {
        var name = opCode.ToString().ToLowerInvariant().Replace('_', '.');
        Add(operand == null ? name : name + " " + operand);
        return s_opCodes[(ushort)opCode];
    }

    /// <summary>
    /// Gets how the listing names a type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    static string GetName(Type type) => type.IsGenericType ? $"{type.Name.Split('`')[0]}<{string.Join(", ", type.GetGenericArguments().Select(GetName))}>" : type.Name;

    /// <summary>
    /// Gets how the listing names a method. Those of the runtime have no type before them.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    static string GetName(MethodBase method)
    {
        var name = method.IsGenericMethod ? $"{method.Name}<{string.Join(", ", method.GetGenericArguments().Select(GetName))}>" : method.Name;
        return method.DeclaringType == typeof(RuntimeMethods) || method.DeclaringType is TypeBuilder ? name : $"{GetName(method.DeclaringType!)}.{name}";
    }

    #region Labels and local variables

    /// <inheritdoc />
    public override Label DefineLabel() => il.DefineLabel();

    /// <inheritdoc />
    public override void MarkLabel(Label label)
    {
        Add("", label);
        il.MarkLabel(label);
    }

    /// <inheritdoc />
    public override LocalBuilder DeclareLocal(Type type)
    {
        _locals.Add(GetName(type));
        return il.DeclareLocal(type);
    }

    /// <inheritdoc />
    public override bool IsSameType(Type first, Type second) => first == second;

    #endregion

    #region Instructions

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode) => il.Emit(Add(opCode));

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, Type type) => il.Emit(Add(opCode, GetName(type)), type);

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, FieldInfo field) => il.Emit(Add(opCode, field.DeclaringType is TypeBuilder ? field.Name : $"{GetName(field.DeclaringType!)}.{field.Name}"), field);

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, MethodBase method)
    {
        if (method is ConstructorInfo constructor)
            il.Emit(Add(opCode, opCode == ILOpCode.Newobj ? GetName(method.DeclaringType!) : GetName(method)), constructor);
        else
            il.Emit(Add(opCode, GetName(method)), (MethodInfo)method);
    }

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, Label target)
    {
        Add(opCode.ToString().ToLowerInvariant().Replace('_', '.'), target);
        il.Emit(s_opCodes[(ushort)opCode], target);
    }

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, LocalBuilder local) => il.Emit(Add(opCode, local.LocalIndex.ToString()), local);

    /// <inheritdoc />
    public override void EmitSwitch(Label[] targets)
    {
        Add("switch", targets);
        il.Emit(OpCodes.Switch, targets);
    }

    /// <inheritdoc />
    public override void EmitClearStack()
    {
        var next = DefineLabel();
        Emit(ILOpCode.Leave, next);
        MarkLabel(next);
    }

    /// <inheritdoc />
    public override void EmitLdstr(string value) => il.Emit(Add(ILOpCode.Ldstr, $"\"{value}\""), value);

    /// <inheritdoc />
    public override void EmitLdc_I4(int value) => il.Emit(Add(ILOpCode.Ldc_i4, value.ToString(CultureInfo.InvariantCulture)), value);

    /// <inheritdoc />
    public override void EmitLdc_I8(long value) => il.Emit(Add(ILOpCode.Ldc_i8, value.ToString(CultureInfo.InvariantCulture)), value);

    /// <inheritdoc />
    public override void EmitLdc_R4(float value) => il.Emit(Add(ILOpCode.Ldc_r4, value.ToString(CultureInfo.InvariantCulture)), value);

    /// <inheritdoc />
    public override void EmitLdc_R8(double value) => il.Emit(Add(ILOpCode.Ldc_r8, value.ToString(CultureInfo.InvariantCulture)), value);

    /// <inheritdoc />
    public override void EmitLdarg(int index) => il.Emit(Add(ILOpCode.Ldarg, index.ToString()), (short)index);

    /// <inheritdoc />
    public override void EmitStarg(int index) => il.Emit(Add(ILOpCode.Starg, index.ToString()), (short)index);

    #endregion

    #region Exception handling

    /// <inheritdoc />
    public override void BeginExceptionBlock()
    {
        Add("try");
        il.BeginExceptionBlock();
    }

    /// <inheritdoc />
    public override void BeginCatchBlock(Type exceptionType)
    {
        Add("catch " + GetName(exceptionType));
        il.BeginCatchBlock(exceptionType);
    }

    /// <inheritdoc />
    public override void BeginFaultBlock()
    {
        Add("fault");
        il.BeginFaultBlock();
    }

    /// <inheritdoc />
    public override void BeginFinallyBlock()
    {
        Add("finally");
        il.BeginFinallyBlock();
    }

    /// <inheritdoc />
    public override void EndExceptionBlock()
    {
        Add("end");
        il.EndExceptionBlock();
    }

    #endregion

    #region Debugging information

    /// <inheritdoc />
    public override void SetLineNumber(int line) => Add("// line " + line);

    /// <inheritdoc />
    public override void BeginScope() => Add("{");

    /// <inheritdoc />
    public override void EndScope() => Add("}");

    /// <inheritdoc />
    public override void SetLocalName(LocalBuilder local, string name) => Add($"// {name} is in {local.LocalIndex}");

    #endregion

}
