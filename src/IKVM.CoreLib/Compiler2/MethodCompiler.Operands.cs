using System;
using System.Reflection.Metadata;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Collections;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Operands: brings them into the form that .NET needs before an instruction is written.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// What has to be done with an operand before an instruction can use it.
    /// </summary>
    enum ConversionKind : byte
    {

        /// <summary>
        /// Nothing.
        /// </summary>
        None,

        /// <summary>
        /// Only the lowest bit of an int counts, so that it is a boolean.
        /// </summary>
        ToBoolean,

        /// <summary>
        /// The verifier has accepted the object without knowing its class, so .NET has to look.
        /// </summary>
        Cast,

        /// <summary>
        /// The value gets the form that it has in a signature.
        /// </summary>
        ToSignature,

        /// <summary>
        /// A boxed value type becomes the address of the value, because its methods are called with that.
        /// </summary>
        Unbox,

        /// <summary>
        /// An object becomes the address of a value of a ghost interface that holds it, because its methods are called with that.
        /// </summary>
        ToGhostAddress,

    }

    /// <summary>
    /// What has to be done with an operand.
    /// </summary>
    /// <param name="Kind"></param>
    /// <param name="Type">The class that the operand is converted to, if the kind needs one.</param>
    readonly record struct Conversion(ConversionKind Kind, TJvmType? Type = default);

    /// <summary>
    /// What has to be done with each operand of the current instruction. The one on top of the stack comes first.
    /// </summary>
    readonly ArrayBuilder<Conversion> _conversions = new();

    /// <summary>
    /// Converts the operands of an instruction that the verifier has accepted without knowing that they have the right type.
    /// </summary>
    /// <param name="index"></param>
    void ConvertOperands(int index)
    {
        var conversions = _analysis.GetConversions(index);
        if (conversions.IsEmpty)
            return;

        var count = 0;
        foreach (var conversion in conversions)
            count = Math.Max(count, conversion.StackIndex + 1);

        SetConversions(count, conversions);
        ApplyConversions(_analysis.GetIncomingStack(index));
    }

    /// <summary>
    /// Converts the operands of a call.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="parameterTypes">The types of the parameters, without the object of an instance method.</param>
    /// <param name="receiver">What has to be done with that object.</param>
    /// <param name="checksReceiver">Whether an exception must be thrown if the object is null, because the call doesn't do that.</param>
    void ConvertArguments(int index, TJvmType[] parameterTypes, Conversion receiver = default, bool checksReceiver = false)
    {
        var conversions = _analysis.GetConversions(index);
        SetConversions(parameterTypes.Length + 1, conversions);

        var needsConversion = !conversions.IsEmpty || receiver.Kind != ConversionKind.None || checksReceiver;
        for (var i = 0; i < parameterTypes.Length; i++)
        {
            if (!NeedsConversionToSignature(parameterTypes[i]))
                continue;

            // SetConversions has set no cast for these, see NeedsOperandCast
            _conversions[parameterTypes.Length - 1 - i] = new(ConversionKind.ToSignature, parameterTypes[i]);
            needsConversion = true;
        }

        if (receiver.Kind != ConversionKind.None)
            _conversions[parameterTypes.Length] = receiver;

        if (needsConversion)
            ApplyConversions(_analysis.GetIncomingStack(index), checksReceiver);
    }

    /// <summary>
    /// Sets <see cref="_conversions"/> to what the verifier has found out about the operands of an instruction.
    /// </summary>
    /// <param name="count">The number of operands.</param>
    /// <param name="conversions"></param>
    void SetConversions(int count, ReadOnlySpan<OperandConversion<TJvmType>> conversions)
    {
        _conversions.Clear();
        _conversions.AddDefault(count);
        foreach (var (stackIndex, type) in conversions)
            if (_types.GetKind(type) == JvmTypeKind.Boolean)
                _conversions[stackIndex] = new(ConversionKind.ToBoolean);
            else if (NeedsOperandCast(_types.GetClass(type)))
                _conversions[stackIndex] = new(ConversionKind.Cast, _types.GetClass(type));
    }

    /// <summary>
    /// Writes the conversions that are in <see cref="_conversions"/>. .NET can only convert the value on top of the stack. So everything above the
    /// deepest one that has to be converted is spilled, and comes back one after the other.
    /// </summary>
    /// <param name="stack"></param>
    /// <param name="checksDeepest">Whether an exception must be thrown if the deepest operand is null.</param>
    void ApplyConversions(OperandStack<TJvmType> stack, bool checksDeepest = false)
    {
        var stackIndex = _conversions.Count - 1;
        while (stackIndex >= 0 && _conversions[stackIndex].Kind == ConversionKind.None && !checksDeepest)
            stackIndex--;

        if (stackIndex < 0)
            return;

        var spilled = Spill(stack, stackIndex);
        if (checksDeepest)
        {
            _il.Emit(ILOpCode.Dup);
            EmitThrowIfNull();
        }

        EmitConversion(_conversions[stackIndex]);
        for (stackIndex--; stackIndex >= 0; stackIndex--)
        {
            Reload(stack[stackIndex], spilled[stackIndex]);
            EmitConversion(_conversions[stackIndex]);
        }
    }

    /// <summary>
    /// Writes the conversion of the value on top of the stack.
    /// </summary>
    /// <param name="conversion"></param>
    void EmitConversion(in Conversion conversion)
    {
        switch (conversion.Kind)
        {
            case ConversionKind.ToBoolean:
                _il.EmitLdc_I4(1);
                _il.Emit(ILOpCode.And);
                break;
            case ConversionKind.Cast:
                EmitOperandCast(conversion.Type!);
                break;
            case ConversionKind.ToSignature:
                _system.EmitConvStackTypeToSignatureType(conversion.Type!, _il, conversion.Type);
                break;
            case ConversionKind.Unbox:
                _il.Emit(ILOpCode.Unbox, _system.GetClrType(conversion.Type!));
                break;
            case ConversionKind.ToGhostAddress:
                EmitGhostAddress(conversion.Type!);
                break;
        }
    }

    /// <summary>
    /// Writes what puts an object into the value type of a ghost interface, and pushes the address of that.
    /// </summary>
    /// <remarks>
    /// The address stays on the stack while the arguments are converted, but those are converted in other local variables.
    /// </remarks>
    /// <param name="ghostType"></param>
    void EmitGhostAddress(TJvmType ghostType)
    {
        var reference = GetTemporary(_system.GetCoreType(CoreType.Object));
        var ghost = GetTemporary(_system.TypeAsSignatureType(ghostType));
        _il.Emit(ILOpCode.Stloc, reference);
        _il.Emit(ILOpCode.Ldloca, ghost);
        _il.Emit(ILOpCode.Ldloc, reference);
        _il.Emit(ILOpCode.Stfld, _system.GetGhostRefField(ghostType));
        _il.Emit(ILOpCode.Ldloca, ghost);
    }

    /// <summary>
    /// Writes what pops an object, and throws an exception if it is null. To find a virtual method .NET has to look at the object.
    /// </summary>
    void EmitThrowIfNull()
    {
        _il.Emit(ILOpCode.Ldvirtftn, _system.GetHelperMethod(HelperMethod.ObjectToString));
        _il.Emit(ILOpCode.Pop);
    }

}
