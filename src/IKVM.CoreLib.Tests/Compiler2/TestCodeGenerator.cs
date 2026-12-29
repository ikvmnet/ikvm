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

    static readonly Dictionary<ushort, OpCode> s_opCodes = typeof(OpCodes).GetFields().Select(i => (OpCode)i.GetValue(null)!).ToDictionary(i => (ushort)i.Value);

    readonly CilListing<Label> _listing = new();
    readonly List<string> _locals = [];

    /// <summary>
    /// Gets the types of the local variables.
    /// </summary>
    public IReadOnlyList<string> Locals => _locals;

    /// <summary>
    /// Lists the instructions.
    /// </summary>
    /// <returns></returns>
    public string[] List() => _listing.ToArray();

    /// <summary>
    /// Adds an instruction to the listing.
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="operand"></param>
    /// <returns>The instruction for the <see cref="ILGenerator"/>.</returns>
    OpCode Add(ILOpCode opCode, string? operand = null)
    {
        _listing.Add(opCode, operand);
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
        _listing.AddLabel(label);
        il.MarkLabel(label);
    }

    /// <inheritdoc />
    public override LocalBuilder DeclareLocal(Type type)
    {
        _locals.Add(GetName(type));
        return il.DeclareLocal(type);
    }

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
        _listing.Add(opCode, [target]);
        il.Emit(s_opCodes[(ushort)opCode], target);
    }

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, LocalBuilder local) => il.Emit(Add(opCode, local.LocalIndex.ToString()), local);

    /// <inheritdoc />
    public override void EmitSwitch(Label[] targets)
    {
        _listing.Add(ILOpCode.Switch, targets);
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
        _listing.Add("try");
        il.BeginExceptionBlock();
    }

    /// <inheritdoc />
    public override void BeginCatchBlock(Type exceptionType)
    {
        _listing.Add("catch " + GetName(exceptionType));
        il.BeginCatchBlock(exceptionType);
    }

    /// <inheritdoc />
    public override void BeginFaultBlock()
    {
        _listing.Add("fault");
        il.BeginFaultBlock();
    }

    /// <inheritdoc />
    public override void BeginFinallyBlock()
    {
        _listing.Add("finally");
        il.BeginFinallyBlock();
    }

    /// <inheritdoc />
    public override void EndExceptionBlock()
    {
        _listing.Add("end");
        il.EndExceptionBlock();
    }

    #endregion

    #region Debugging information

    /// <inheritdoc />
    public override void SetLineNumber(int line) => _listing.Add("// line " + line);

    /// <inheritdoc />
    public override void BeginScope() => _listing.Add("{");

    /// <inheritdoc />
    public override void EndScope() => _listing.Add("}");

    /// <inheritdoc />
    public override void SetLocalName(LocalBuilder local, string name) => _listing.Add($"// {name} is in {local.LocalIndex}");

    #endregion

}
