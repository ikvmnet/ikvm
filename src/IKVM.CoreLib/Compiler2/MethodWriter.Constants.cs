using System;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler;

using ConstantHandle = IKVM.ByteCode.ConstantHandle;

namespace IKVM.CoreLib.Compiler2;

/// <remarks>
/// <para>
/// Constants that have to be resolved: strings, classes, method types and method handles.
/// </para>
/// </remarks>
partial class MethodWriter<TContext, TCilGenerator, TJvmClassMethod, TJvmType, TJvmField, TJvmMethod, TClrType, TClrField, TClrMethod, TLabel, TLocal>
{

    /// <summary>
    /// Gets whether an instruction pushes a string constant, which can't fail.
    /// </summary>
    /// <param name="instruction"></param>
    /// <returns></returns>
    bool IsString(in JvmInstruction instruction) => instruction.ConstantKind == ConstantKind.String && !_context.IsLiveObject((StringConstantHandle)instruction.Constant);

    /// <summary>
    /// Writes ldc for a constant that has to be resolved.
    /// </summary>
    /// <param name="instruction"></param>
    void CompileConstant(in JvmInstruction instruction)
    {
        if (FindConstantError(instruction) is { } error)
            EmitError(error);
        else
            EmitConstant(_il, instruction.Constant);
    }

    /// <summary>
    /// Finds the error that the JVM throws when a constant can't be resolved (JVMS 5.4.3).
    /// </summary>
    /// <param name="instruction">The instruction that pushes the constant.</param>
    /// <returns><c>null</c> if it can be resolved, or if that is unknown until the code is executed.</returns>
    LinkageError? FindConstantError(in JvmInstruction instruction) => instruction.ConstantKind switch
    {
        ConstantKind.Class => FindMissingClass(GetClass(instruction)),
        ConstantKind.MethodType => FindMissingClassInDescriptor((MethodTypeConstantHandle)instruction.Constant),
        ConstantKind.MethodHandle => FindMethodHandleError((MethodHandleConstantHandle)instruction.Constant),
        _ => null,
    };

    /// <summary>
    /// Writes the load of a constant, for ldc or as an argument of a bootstrap method.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant"></param>
    void EmitConstant(TCilGenerator il, ConstantHandle constant)
    {
        switch (constant.Kind)
        {
            case ConstantKind.Integer:
                il.EmitLdc_I4(_context.GetInt32Bits(constant));
                break;
            case ConstantKind.Long:
                il.EmitLdc_I8(_context.GetInt64Bits(constant));
                break;
            case ConstantKind.Float:
                il.EmitLdc_R4(BitConverter.ToSingle(BitConverter.GetBytes(_context.GetInt32Bits(constant)), 0));
                break;
            case ConstantKind.Double:
                il.EmitLdc_R8(BitConverter.Int64BitsToDouble(_context.GetInt64Bits(constant)));
                break;
            case ConstantKind.String when _context.IsLiveObject((StringConstantHandle)constant):
                _context.EmitLiveObject((StringConstantHandle)constant, il);
                break;
            case ConstantKind.String:
                il.EmitLdstr(_context.GetString((StringConstantHandle)constant));
                break;
            case ConstantKind.Class:
                EmitClass(il, _context.GetClass((ClassConstantHandle)constant));
                break;
            case ConstantKind.MethodHandle:
                EmitMethodHandle(il, (MethodHandleConstantHandle)constant);
                break;
            case ConstantKind.MethodType:
                EmitMethodType(il, (MethodTypeConstantHandle)constant);
                break;
            case ConstantKind.Dynamic:
                throw new NotSupportedException("There is no CIL yet for a dynamic constant (JVMS 4.4.10)");
            default:
                throw new InvalidOperationException();
        }
    }

    /// <summary>
    /// Writes the load of the java.lang.Class of a type.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="type"></param>
    void EmitClass(TCilGenerator il, TJvmType type)
    {
        if (_context.IsUnloadable(type))
            _context.EmitDynamicClassLiteral(type, il, _isLambdaForm);
        else
            _context.EmitClassLiteral(type, il);
    }

    /// <summary>
    /// Writes the load of a method handle constant. A field keeps the method handle when it has been found for the first time.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant"></param>
    void EmitMethodHandle(TCilGenerator il, MethodHandleConstantHandle constant)
    {
        il.Emit(ILOpCode.Ldsflda, _context.GetMethodHandleCacheField(constant));
        EmitMemberNames(il, _context.GetMethodHandleKind(constant), _context.GetMethodHandleReference(constant));
        _context.EmitCallerID(il, _isLambdaForm);
        il.Emit(ILOpCode.Call, _context.GetHelperMethod(HelperMethod.DynamicLoadMethodHandle));
    }

    /// <summary>
    /// Writes the loads of everything that names a field or a method.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="kind"></param>
    /// <param name="constant">The constant that names the field or the method.</param>
    void EmitMemberNames(TCilGenerator il, MethodHandleKind kind, RefConstantHandle constant)
    {
        il.EmitLdc_I4((int)kind);
        il.EmitLdstr(_context.GetConstantClassName(constant));
        il.EmitLdstr(_context.GetConstantName(constant));
        il.EmitLdstr(_context.GetConstantDescriptor(constant));
    }

    /// <summary>
    /// Writes the load of a method type constant.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant"></param>
    void EmitMethodType(TCilGenerator il, MethodTypeConstantHandle constant)
    {
        if (!HasUnloadableType(constant))
        {
            il.Emit(ILOpCode.Ldsfld, _context.GetMethodTypeField(constant));
            return;
        }

        il.Emit(ILOpCode.Ldsflda, _context.GetMethodTypeCacheField(constant));
        EmitDynamicMethodType(il, constant);
    }

    /// <summary>
    /// Writes the load of a method type with a class that can't be loaded now. The address of a field or a local variable for it is on the stack.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="constant">The constant for the method type or the call site.</param>
    void EmitDynamicMethodType(TCilGenerator il, ConstantHandle constant)
    {
        il.EmitLdstr(_context.GetConstantDescriptor(constant));
        _context.EmitCallerID(il, _isLambdaForm);
        il.Emit(ILOpCode.Call, _context.GetHelperMethod(HelperMethod.DynamicLoadMethodType));
    }

}
