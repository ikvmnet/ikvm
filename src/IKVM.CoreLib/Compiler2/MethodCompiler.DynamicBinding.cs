using System.Collections.Generic;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Dynamic binding: a field or a method of a class that can't be loaded now is looked for when the code is executed for the first time. The
/// same is done for what only the host class can use, and for what .NET can't call directly.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// The static methods of the class that look for a field or a method when they are called for the first time, and use it. All methods of the
    /// class share them. A lambda form has the access rights of its caller, so it needs its own.
    /// </summary>
    readonly Dictionary<(int ConstantIndex, MethodHandleKind Kind, bool IsLambdaForm), TClrMethod> _stubs = [];

    /// <summary>
    /// Gets whether a field is looked for when the code is executed: it isn't there now, or only the host class can access it.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    bool IsBoundDynamically(ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant) => constant.GetField() is not { } field || !IsAccessibleWithoutHostRights(field, constant.GetClassType()!);

    /// <summary>
    /// Gets whether a method is looked for when the code is executed: its class isn't there now, only the host class can call it, or .NET can't call
    /// it directly.
    /// </summary>
    /// <param name="constant"></param>
    /// <param name="method">The method, or <c>null</c> if there is none.</param>
    /// <returns></returns>
    bool IsBoundDynamically(ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, TJvmMethod? method)
    {
        // an interface that can't be loaded still has the methods of java.lang.Object
        var type = constant.GetClassType()!;
        return method == null || _system.IsUnloadable(type) || !IsAccessibleWithoutHostRights(method, type) || _system.IsDynamicOnly(method);
    }

    /// <summary>
    /// Writes an access that looks for the field when it is executed for the first time.
    /// </summary>
    /// <param name="constant"></param>
    /// <param name="instruction"></param>
    void CompileDynamicFieldAccess(ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, in JvmInstruction instruction)
    {
        var type = constant.GetFieldType()!;
        var isStore = IsStore(instruction.OpCode);
        if (isStore)
            EmitConversionToSignature(_il, type);

        _il.Emit(ILOpCode.Call, GetFieldStub(instruction.ConstantIndex, constant, instruction.OpCode));
        if (!isStore)
            EmitConversionFromSignature(_il, type);
    }

    /// <summary>
    /// Writes a call that looks for the method when it is executed for the first time.
    /// </summary>
    /// <param name="index"></param>
    /// <param name="constant"></param>
    /// <param name="createsObject"></param>
    /// <param name="usesHostRights">Whether the call has the access rights of the host class.</param>
    void CompileDynamicCall(int index, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, bool createsObject, bool usesHostRights)
    {
        // the stub gets the address of a ghost interface, like the methods of the interface
        var type = constant.GetClassType()!;
        var hasReceiver = _code[index].OpCode != OpCode.InvokeStatic && constant.Name != StringConstants.INIT;
        var receiver = !hasReceiver || !NeedsConversionToSignature(type) ? default : new Conversion(_system.IsGhost(type) ? ConversionKind.ToGhostAddress : ConversionKind.ToSignature, type);
        ConvertArguments(index, constant.GetArgTypes()!, receiver);

        var kind = GetMethodHandleKind(_code[index].OpCode, createsObject);
        _il.Emit(ILOpCode.Call, GetMethodStub(_code[index].ConstantIndex, constant, kind, usesHostRights));
        if (createsObject)
        {
            StoreCreatedObject(index, constant);
            return;
        }

        ConvertResult(constant.GetRetType()!);
        StoreInitializedThis(index, constant);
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
    /// <param name="constantIndex"></param>
    /// <param name="constant"></param>
    /// <param name="opCode"></param>
    /// <returns></returns>
    TClrMethod GetFieldStub(int constantIndex, ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, OpCode opCode)
    {
        var kind = GetMethodHandleKind(opCode, createsObject: false);
        if (_stubs.TryGetValue((constantIndex, kind, _isLambdaForm), out var stub))
            return stub;

        var fieldType = constant.GetFieldType()!;
        TJvmType[] parameterTypes = opCode switch
        {
            OpCode.GetField => [constant.GetClassType()!],
            OpCode.GetStatic => [],
            OpCode.PutField => [constant.GetClassType()!, fieldType],
            _ => [fieldType],
        };

        // if there is a field all the same, only the host class can access it
        stub = DefineStub(kind, constant, parameterTypes, IsStore(opCode) ? _system.TypeOfVoid : fieldType, usesHostRights: constant.GetField() != null);
        _stubs.Add((constantIndex, kind, _isLambdaForm), stub);
        return stub;
    }

    /// <summary>
    /// Gets a method that calls another one.
    /// </summary>
    /// <param name="constantIndex"></param>
    /// <param name="constant"></param>
    /// <param name="kind"></param>
    /// <param name="usesHostRights"></param>
    /// <returns></returns>
    TClrMethod GetMethodStub(int constantIndex, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, MethodHandleKind kind, bool usesHostRights)
    {
        if (_stubs.TryGetValue((constantIndex, kind, _isLambdaForm), out var stub))
            return stub;

        stub = kind switch
        {
            MethodHandleKind.InvokeStatic => DefineStub(kind, constant, constant.GetArgTypes()!, constant.GetRetType()!, usesHostRights),
            MethodHandleKind.NewInvokeSpecial => DefineStub(kind, constant, constant.GetArgTypes()!, constant.GetClassType()!, usesHostRights),
            _ => DefineStub(kind, constant, [constant.GetClassType()!, .. constant.GetArgTypes()!], constant.GetRetType()!, usesHostRights),
        };

        _stubs.Add((constantIndex, kind, _isLambdaForm), stub);
        return stub;
    }

    /// <summary>
    /// Creates a method that accesses a field or calls another method.
    /// </summary>
    /// <param name="kind"></param>
    /// <param name="constant"></param>
    /// <param name="parameterTypes"></param>
    /// <param name="returnType"></param>
    /// <param name="usesHostRights"></param>
    /// <returns></returns>
    TClrMethod DefineStub(MethodHandleKind kind, ConstantPoolItemFMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> constant, TJvmType[] parameterTypes, TJvmType returnType, bool usesHostRights)
    {
        // like the methods of a ghost interface, the stub gets the address of the value with the object
        var takesAddress = kind is MethodHandleKind.InvokeVirtual or MethodHandleKind.InvokeInterface or MethodHandleKind.InvokeSpecial && _system.IsGhost(parameterTypes[0]);
        var delegateType = _system.CreateMethodHandleDelegateType(parameterTypes, returnType);
        var field = _compilingClass.DefineMethodHandleInvokeCacheField(delegateType);
        return _compilingClass.DefineMethodHandleDispatchStub(returnType, parameterTypes, takesAddress, il =>
        {
            // look for the member, if this hasn't happened yet
            var isFound = il.DefineLabel();
            il.Emit(ILOpCode.Ldsfld, field);
            il.Emit(ILOpCode.Brtrue, isFound);
            EmitMemberNames(il, kind, constant.Class, constant.Name, constant.Signature);
            if (usesHostRights)
                _compilingClass.EmitHostCallerID(il);
            else
                _compilingClass.EmitCallerID(il, _isLambdaForm);

            il.Emit(ILOpCode.Call, _system.GetHelperMethod(GenericHelperMethod.DynamicBinderMemberLookup, delegateType));
            il.Emit(ILOpCode.Volatile);
            il.Emit(ILOpCode.Stsfld, field);
            il.MarkLabel(isFound);

            // call the delegate
            il.Emit(ILOpCode.Ldsfld, field);
            for (var i = 0; i < parameterTypes.Length; i++)
            {
                il.EmitLdarg(i);
                if (i == 0 && takesAddress)
                    il.Emit(ILOpCode.Ldobj, _system.TypeAsSignatureType(parameterTypes[0]));
            }

            EmitDelegateCall(il, delegateType);
            il.Emit(ILOpCode.Ret);
        });
    }

    /// <summary>
    /// Writes the call of a delegate. If it has more parameters than a delegate type of .NET can have, the last ones are packed into objects.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="delegateType"></param>
    void EmitDelegateCall(TCodeEmitter il, TClrType delegateType)
    {
        foreach (var constructor in _system.GetArgumentPackConstructors(delegateType))
            il.Emit(ILOpCode.Newobj, constructor);

        il.Emit(ILOpCode.Callvirt, _system.GetDelegateInvokeMethod(delegateType));
    }

    #endregion

}
