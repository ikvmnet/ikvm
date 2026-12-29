using System;
using System.Globalization;
using System.Reflection.Metadata;

using IKVM.CoreLib.Cil;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Lists the instructions of a method, and does nothing else with them.
/// </summary>
sealed class ListingGenerator : CilGenerator<FakeClrType, FakeClrField, FakeClrMethod, FakeLabel, FakeLocal>
{

    readonly CilListing<FakeLabel> _listing = new();
    int _labelCount;
    int _localCount;

    /// <summary>
    /// Lists the instructions.
    /// </summary>
    /// <returns></returns>
    public string[] List() => _listing.ToArray();

    #region Labels and local variables

    /// <inheritdoc />
    public override FakeLabel DefineLabel() => new(_labelCount++);

    /// <inheritdoc />
    public override void MarkLabel(FakeLabel label) => _listing.AddLabel(label);

    /// <inheritdoc />
    public override FakeLocal DeclareLocal(FakeClrType type) => new(_localCount++);

    #endregion

    #region Instructions

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode) => _listing.Add(opCode);

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, FakeClrType type) => _listing.Add(opCode, type.Name);

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, FakeClrField field) => _listing.Add(opCode, field.Name);

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, FakeClrMethod method) => _listing.Add(opCode, method.Name);

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, FakeLabel target) => _listing.Add(opCode, [target]);

    /// <inheritdoc />
    public override void Emit(ILOpCode opCode, FakeLocal local) => _listing.Add(opCode, local.Number.ToString());

    /// <inheritdoc />
    public override void EmitSwitch(FakeLabel[] targets) => _listing.Add(ILOpCode.Switch, targets);

    /// <inheritdoc />
    public override void EmitClearStack() => _listing.Add("clear stack");

    /// <inheritdoc />
    public override void EmitLdstr(string value) => _listing.Add(ILOpCode.Ldstr, $"\"{value}\"");

    /// <inheritdoc />
    public override void EmitLdc_I4(int value) => _listing.Add(ILOpCode.Ldc_i4, value.ToString(CultureInfo.InvariantCulture));

    /// <inheritdoc />
    public override void EmitLdc_I8(long value) => _listing.Add(ILOpCode.Ldc_i8, value.ToString(CultureInfo.InvariantCulture));

    /// <inheritdoc />
    public override void EmitLdc_R4(float value) => _listing.Add(ILOpCode.Ldc_r4, value.ToString(CultureInfo.InvariantCulture));

    /// <inheritdoc />
    public override void EmitLdc_R8(double value) => _listing.Add(ILOpCode.Ldc_r8, value.ToString(CultureInfo.InvariantCulture));

    /// <inheritdoc />
    public override void EmitLdarg(int index) => _listing.Add(ILOpCode.Ldarg, index.ToString());

    /// <inheritdoc />
    public override void EmitStarg(int index) => _listing.Add(ILOpCode.Starg, index.ToString());

    #endregion

    #region Exception handling

    /// <inheritdoc />
    public override void BeginExceptionBlock() => _listing.Add("try");

    /// <inheritdoc />
    public override void BeginCatchBlock(FakeClrType exceptionType) => _listing.Add($"catch {exceptionType.Name}");

    /// <inheritdoc />
    public override void BeginFaultBlock() => _listing.Add("fault");

    /// <inheritdoc />
    public override void BeginFinallyBlock() => _listing.Add("finally");

    /// <inheritdoc />
    public override void EndExceptionBlock() => _listing.Add("end");

    #endregion

    #region Debugging information

    /// <inheritdoc />
    public override void SetLineNumber(int line) => throw new NotSupportedException();

    /// <inheritdoc />
    public override void BeginScope() => throw new NotSupportedException();

    /// <inheritdoc />
    public override void EndScope() => throw new NotSupportedException();

    /// <inheritdoc />
    public override void SetLocalName(FakeLocal local, string name) => throw new NotSupportedException();

    #endregion

}
