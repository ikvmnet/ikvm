using System.Collections.Generic;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Dynamic binding: a field or a method of a class that can't be loaded now is looked for when the code is executed for the first time. The
/// same is done for what only the host class can use, and for what .NET can't call directly.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The static methods of the class that look for a field or a method when they are called for the first time, and use it. All methods of the
    /// class share them. A lambda form has the access rights of its caller, so it needs its own.
    /// </summary>
    readonly Dictionary<(int ConstantIndex, MethodHandleKind Kind, bool IsLambdaForm), TClrMethod> _stubs = [];

    /// <summary>
    /// Gets the field that a constant names, if .NET can access it directly. Otherwise it is looked for when the code is executed: it isn't there now,
    /// or only the host class can access it.
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <returns>Nil if .NET can't access it directly.</returns>
    TJvmField? GetDirectField(int constantIndex)
    {
        var field = _context.GetField(constantIndex);
        return !_context.IsNil(field) && IsAccessibleWithoutHostRights(field, _context.GetClass(constantIndex)) ? field : default;
    }

    /// <summary>
    /// Gets whether a method is looked for when the code is executed, although it is known now: its class isn't there, only the host class can call it, or
    /// .NET can't call it directly.
    /// </summary>
    /// <param name="type">The class that the constant names. If it is an interface that can't be loaded, it still has the methods of java.lang.Object.</param>
    /// <param name="method"></param>
    /// <returns></returns>
    bool IsBoundDynamically(TJvmType type, TJvmMethod method) => _context.IsUnloadable(type) || !IsAccessibleWithoutHostRights(method, type) || _context.IsDynamicOnly(method);

    /// <summary>
    /// Writes an access that looks for the field when it is executed for the first time.
    /// </summary>
    /// <param name="instruction"></param>
    void CompileDynamicFieldAccess(in JvmInstruction instruction)
    {
        var type = _context.GetFieldType(instruction.ConstantIndex);
        if (instruction.StoresField)
            EmitConversionToSignature(_il, type);

        _il.Emit(ILOpCode.Call, GetFieldStub(instruction));
        if (!instruction.StoresField)
            EmitConversionFromSignature(_il, type);
    }

    /// <summary>
    /// Writes a call that looks for the method when it is executed for the first time.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="createsObject"></param>
    /// <param name="usesHostRights">Whether the call has the access rights of the host class.</param>
    void CompileDynamicCall(int index, bool createsObject, bool usesHostRights)
    {
        // the stub gets the address of a ghost interface, like the methods of the interface
        var constantIndex = _code[index].ConstantIndex;
        var type = _context.GetClass(constantIndex);
        var hasReceiver = _code[index].OpCode != OpCode.InvokeStatic && !InvokesConstructor(_code[index]);
        var receiver = !hasReceiver || !NeedsConversionToSignature(type) ? default : new Conversion(_context.IsGhost(type) ? ConversionKind.ToGhostAddress : ConversionKind.ToSignature, type);
        ConvertArguments(index, GetParameterTypes(constantIndex), receiver);

        var kind = GetMethodHandleKind(_code[index].OpCode, createsObject);
        _il.Emit(ILOpCode.Call, GetMethodStub(constantIndex, kind, usesHostRights));
        if (createsObject)
        {
            StoreCreatedObject(index);
            return;
        }

        ConvertResult(_context.GetReturnType(constantIndex));
        StoreInitializedThis(index);
    }

    /// <summary>
    /// Gets the kind of method handle that does the same as an instruction (JVMS 5.4.3.5).
    /// </summary>
    /// <param name="opCode"></param>
    /// <param name="createsObject"></param>
    /// <returns></returns>
    static MethodHandleKind GetMethodHandleKind(OpCode opCode, bool createsObject) => opCode switch
    {
        OpCode.GetField => MethodHandleKind.GetField,
        OpCode.GetStatic => MethodHandleKind.GetStatic,
        OpCode.PutField => MethodHandleKind.PutField,
        OpCode.PutStatic => MethodHandleKind.PutStatic,
        OpCode.InvokeStatic => MethodHandleKind.InvokeStatic,
        OpCode.InvokeInterface => MethodHandleKind.InvokeInterface,
        OpCode.InvokeSpecial => createsObject ? MethodHandleKind.NewInvokeSpecial : MethodHandleKind.InvokeSpecial,
        _ => MethodHandleKind.InvokeVirtual,
    };

    #region Stubs

    /// <summary>
    /// Gets a method that accesses a field.
    /// </summary>
    /// <param name="instruction">The instruction that does the same.</param>
    /// <returns></returns>
    TClrMethod GetFieldStub(in JvmInstruction instruction)
    {
        var constantIndex = instruction.ConstantIndex;
        var kind = GetMethodHandleKind(instruction.OpCode, createsObject: false);
        if (_stubs.TryGetValue((constantIndex, kind, _isLambdaForm), out var stub))
            return stub;

        var fieldType = _context.GetFieldType(constantIndex);
        TJvmType[] parameterTypes = instruction.OpCode switch
        {
            OpCode.GetField => [_context.GetClass(constantIndex)],
            OpCode.GetStatic => [],
            OpCode.PutField => [_context.GetClass(constantIndex), fieldType],
            _ => [fieldType],
        };

        // if there is a field all the same, only the host class can access it
        stub = DefineStub(kind, constantIndex, parameterTypes, instruction.StoresField ? _context.TypeOfVoid : fieldType, usesHostRights: !_context.IsNil(_context.GetField(constantIndex)));
        _stubs.Add((constantIndex, kind, _isLambdaForm), stub);
        return stub;
    }

    /// <summary>
    /// Gets a method that calls another one.
    /// </summary>
    /// <param name="constantIndex">The constant that names the other method.</param>
    /// <param name="kind"></param>
    /// <param name="usesHostRights"></param>
    /// <returns></returns>
    TClrMethod GetMethodStub(int constantIndex, MethodHandleKind kind, bool usesHostRights)
    {
        if (_stubs.TryGetValue((constantIndex, kind, _isLambdaForm), out var stub))
            return stub;

        TJvmType[] parameterTypes = kind is MethodHandleKind.InvokeStatic or MethodHandleKind.NewInvokeSpecial
            ? [.. GetParameterTypes(constantIndex)]
            : [_context.GetClass(constantIndex), .. GetParameterTypes(constantIndex)];

        stub = DefineStub(kind, constantIndex, parameterTypes, kind == MethodHandleKind.NewInvokeSpecial ? _context.GetClass(constantIndex) : _context.GetReturnType(constantIndex), usesHostRights);
        _stubs.Add((constantIndex, kind, _isLambdaForm), stub);
        return stub;
    }

    /// <summary>
    /// Creates a method that accesses a field or calls another method.
    /// </summary>
    /// <param name="kind"></param>
    /// <param name="constantIndex">The constant that names the field or the other method.</param>
    /// <param name="parameterTypes"></param>
    /// <param name="returnType"></param>
    /// <param name="usesHostRights"></param>
    /// <returns></returns>
    TClrMethod DefineStub(MethodHandleKind kind, int constantIndex, TJvmType[] parameterTypes, TJvmType returnType, bool usesHostRights)
    {
        // like the methods of a ghost interface, the stub gets the address of the value with the object
        var takesAddress = kind is MethodHandleKind.InvokeVirtual or MethodHandleKind.InvokeInterface or MethodHandleKind.InvokeSpecial && _context.IsGhost(parameterTypes[0]);
        var delegateType = _context.GetDelegateType(parameterTypes, returnType);
        var field = _context.DefineDelegateField(delegateType);
        var stub = _context.DefineStub(parameterTypes, returnType, takesAddress, out var il);

        // look for the member, if this hasn't happened yet
        var isFound = il.DefineLabel();
        il.Emit(ILOpCode.Ldsfld, field);
        il.Emit(ILOpCode.Brtrue, isFound);
        EmitMemberNames(il, kind, constantIndex);
        if (usesHostRights)
            _context.EmitHostCallerID(il);
        else
            _context.EmitCallerID(il, _isLambdaForm);

        il.Emit(ILOpCode.Call, _context.GetHelperMethod(GenericHelperMethod.DynamicBinderMemberLookup, delegateType));
        il.Emit(ILOpCode.Volatile);
        il.Emit(ILOpCode.Stsfld, field);
        il.MarkLabel(isFound);

        // call the delegate
        il.Emit(ILOpCode.Ldsfld, field);
        for (var i = 0; i < parameterTypes.Length; i++)
        {
            il.EmitLdarg(i);
            if (i == 0 && takesAddress)
                il.Emit(ILOpCode.Ldobj, _context.TypeAsSignatureType(parameterTypes[0]));
        }

        EmitDelegateCall(il, delegateType);
        il.Emit(ILOpCode.Ret);
        _context.FinishMethod(il);
        return stub;
    }

    /// <summary>
    /// Writes the call of a delegate. If it has more parameters than a delegate type of .NET can have, the last ones are packed into objects.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="delegateType"></param>
    void EmitDelegateCall(TCilGenerator il, TClrType delegateType)
    {
        foreach (var constructor in _context.GetArgumentPackConstructors(delegateType))
            il.Emit(ILOpCode.Newobj, constructor);

        il.Emit(ILOpCode.Callvirt, _context.GetDelegateInvokeMethod(delegateType));
    }

    #endregion

}
