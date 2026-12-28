using System;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;

using ConstantHandle = IKVM.ByteCode.ConstantHandle;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Constants that have to be resolved: strings, classes, method types and method handles.
/// </para>
/// </remarks>
partial class MethodCompiler<TCompilerSystem, TCompilingClass, TJvmClassSystem, TJvmVerifierSystem, TJvmLinkerSystem, TJvmClass, TJvmClassMethod, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// Gets whether an instruction pushes a string constant, which can't fail.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    bool IsString(in JvmInstruction instruction) =>
        instruction.OpCode == OpCode.Ldc
        && !instruction.IsNumericConstant
        && _classFile.GetConstantPoolConstantType(instruction.ConstantIndex) == ConstantType.String;

    /// <summary>
    /// Writes ldc for a constant that has to be resolved.
    /// </summary>
    /// <param name="instruction"></param>
    void CompileConstant(in JvmInstruction instruction)
    {
        var index = (ushort)instruction.ConstantIndex;
        if (FindError(index) is { } error)
            EmitError(error);
        else
            EmitConstant(_il, new(ConstantKind.Unknown, index));
    }

    /// <summary>
    /// Finds the error that the JVM throws when a constant can't be resolved (JVMS 5.4.3).
    /// </summary>
    /// <param name="index"></param>
    /// <returns><c>null</c> if it can be resolved, or if that is unknown until the code is executed.</returns>
    LinkageError? FindError(ushort index) => _classFile.GetConstantPoolConstantType(index) switch
    {
        ConstantType.Class => FindMissingClass(_classFile.GetConstantPoolClassType(index)),
        ConstantType.MethodType => FindMissingClass(_classFile.GetConstantPoolConstantMethodType(index)),
        ConstantType.MethodHandle => FindError(_classFile.GetConstantPoolConstantMethodHandle(index)),
        _ => null,
    };

    /// <summary>
    /// Writes the load of a constant, for ldc or as an argument of a bootstrap method.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant"></param>
    void EmitConstant(TCodeEmitter il, ConstantHandle constant)
    {
        switch (_classFile.GetConstantPoolConstantType(constant))
        {
            case ConstantType.Integer:
                il.EmitLdc_I4(_classFile.GetConstantPoolConstantInteger((IntegerConstantHandle)constant));
                break;
            case ConstantType.Long:
                il.EmitLdc_I8(_classFile.GetConstantPoolConstantLong((LongConstantHandle)constant));
                break;
            case ConstantType.Float:
                il.EmitLdc_R4(_classFile.GetConstantPoolConstantFloat((FloatConstantHandle)constant));
                break;
            case ConstantType.Double:
                il.EmitLdc_R8(_classFile.GetConstantPoolConstantDouble((DoubleConstantHandle)constant));
                break;
            case ConstantType.String:
                il.EmitLdstr(_classFile.GetConstantPoolConstantString((StringConstantHandle)constant));
                break;
            case ConstantType.Class:
                EmitClass(il, _classFile.GetConstantPoolClassType((ClassConstantHandle)constant));
                break;
            case ConstantType.MethodHandle:
                EmitMethodHandle(il, (MethodHandleConstantHandle)constant);
                break;
            case ConstantType.MethodType:
                EmitMethodType(il, (MethodTypeConstantHandle)constant);
                break;
            case ConstantType.LiveObject:
                _compilingClass.EmitLiveObjectLoad(il, _classFile.GetConstantPoolConstantLiveObject(constant.Slot));
                break;
            default:
                throw new InvalidOperationException();
        }
    }

    /// <summary>
    /// Writes the load of the java.lang.Class of a type.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="type"></param>
    void EmitClass(TCodeEmitter il, TJvmType type)
    {
        if (_system.IsUnloadable(type))
            _compilingClass.EmitDynamicClassLiteral(il, type, _isLambdaForm);
        else
            _system.EmitClassLiteral(type, il);
    }

    /// <summary>
    /// Writes the load of a method handle constant. A field keeps the method handle when it has been found for the first time.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="handle"></param>
    void EmitMethodHandle(TCodeEmitter il, MethodHandleConstantHandle handle)
    {
        var constant = _classFile.GetConstantPoolConstantMethodHandle(handle);
        il.Emit(ILOpCode.Ldsflda, _compilingClass.GetMethodHandleCacheField(handle));
        EmitMemberNames(il, constant.Kind, constant.Class!, constant.Name!, constant.Signature!);
        _compilingClass.EmitCallerID(il, _isLambdaForm);
        il.Emit(ILOpCode.Call, _system.GetHelperMethod(HelperMethod.DynamicLoadMethodHandle));
    }

    /// <summary>
    /// Writes the loads of everything that names a field or a method.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="kind"></param>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    static void EmitMemberNames(TCodeEmitter il, MethodHandleKind kind, string className, string name, string descriptor)
    {
        il.EmitLdc_I4((int)kind);
        il.EmitLdstr(className);
        il.EmitLdstr(name);
        il.EmitLdstr(descriptor);
    }

    /// <summary>
    /// Writes the load of a method type constant.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="handle"></param>
    void EmitMethodType(TCodeEmitter il, MethodTypeConstantHandle handle)
    {
        var constant = _classFile.GetConstantPoolConstantMethodType(handle);
        if (!HasUnloadableType(constant.GetArgTypes(), constant.GetRetType()))
        {
            il.Emit(ILOpCode.Ldsfld, _compilingClass.GetMethodTypeField(handle));
            return;
        }

        il.Emit(ILOpCode.Ldsflda, _compilingClass.GetMethodTypeCacheField(handle));
        EmitDynamicMethodType(il, constant.Signature);
    }

    /// <summary>
    /// Writes the load of a method type for a signature with a class that can't be loaded now. The address of a field or a local variable for it
    /// is on the stack.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="descriptor"></param>
    void EmitDynamicMethodType(TCodeEmitter il, string descriptor)
    {
        il.EmitLdstr(descriptor);
        _compilingClass.EmitCallerID(il, _isLambdaForm);
        il.Emit(ILOpCode.Call, _system.GetHelperMethod(HelperMethod.DynamicLoadMethodType));
    }

    /// <summary>
    /// Gets whether one of the types in a signature can't be loaded now.
    /// </summary>
    /// <param name="parameterTypes"></param>
    /// <param name="returnType"></param>
    /// <returns></returns>
    bool HasUnloadableType(TJvmType[] parameterTypes, TJvmType returnType)
    {
        foreach (var type in parameterTypes)
            if (_system.IsUnloadable(type))
                return true;

        return _system.IsUnloadable(returnType);
    }

}
