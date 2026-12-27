/*
  Copyright (C) 2002-2015 Jeroen Frijters

  This software is provided 'as-is', without any express or implied
  warranty.  In no event will the authors be held liable for any damages
  arising from the use of this software.

  Permission is granted to anyone to use this software for any purpose,
  including commercial applications, and to alter it and redistribute it
  freely, subject to the following restrictions:

  1. The origin of this software must not be misrepresented; you must not
     claim that you wrote the original software. If you use this software
     in a product, an acknowledgment in the product documentation would be
     appreciated but is not required.
  2. Altered source versions must be plainly marked as such, and must not be
     misrepresented as being the original software.
  3. This notice may not be removed or altered from any source distribution.

  Jeroen Frijters
  jeroen@frijters.net
  
*/
using System;

using IKVM.ByteCode;
using IKVM.CoreLib.Linking;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

// the fields and methods that are bound when they are first used: those of a class that could not be loaded, those that
// only the class's host may use, and those that can only be called dynamically
sealed partial class Compiler<TCompilerSystem, TCompilingClass, TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod>
{

    /// <summary>
    /// The stub that reads or writes a field, for all methods of the class.
    /// </summary>
    sealed class DynamicFieldStub
    {

        /// <summary>
        /// The stub, or <c>null</c> as long as no code needs it.
        /// </summary>
        internal MethodInfo Method;

    }

    /// <summary>
    /// Emits a read or write of a field that is bound at run time, as a call to a stub. All methods of the class that read the
    /// field share one stub, and those that write it another.
    /// </summary>
    /// <param name="instr">The instruction that reads or writes the field.</param>
    /// <param name="i">The index of the instruction.</param>
    void DynamicGetPutField(Instruction instr, int i)
    {
        MethodHandleKind kind;
        switch (instr.NormalizedOpCode)
        {
            case NormalizedOpCode.DynamicGetField:
                Profiler.Count("EmitDynamicGetfield");
                kind = MethodHandleKind.GetField;
                break;
            case NormalizedOpCode.DynamicPutField:
                Profiler.Count("EmitDynamicPutfield");
                kind = MethodHandleKind.PutField;
                break;
            case NormalizedOpCode.DynamicGetStatic:
                Profiler.Count("EmitDynamicGetstatic");
                kind = MethodHandleKind.GetStatic;
                break;
            case NormalizedOpCode.DynamicPutStatic:
                Profiler.Count("EmitDynamicPutstatic");
                kind = MethodHandleKind.PutStatic;
                break;
            default:
                throw new InvalidOperationException();
        }

        var cpi = classFile.GetFieldref(checked((ushort)instr.Arg1));
        var fieldType = cpi.GetFieldType();
        if (kind == MethodHandleKind.PutField || kind == MethodHandleKind.PutStatic)
        {
            system.EmitConvStackTypeToSignatureType(fieldType, ilGenerator, GetStackTypeWrapper(i, 0));
            if (strictfp)
            {
                // no need to convert
            }
            else if (fieldType == system.TypeOfDouble)
            {
                ilGenerator.Emit(OpCodes.Conv_R8);
            }
        }

        var stub = compilingClass.GetValue<DynamicFieldStub>(instr.Arg1 | ((byte)kind << 24));
        stub.Method ??= DefineDynamicFieldStub(kind, cpi);
        ilGenerator.Emit(OpCodes.Call, stub.Method);

        if (kind == MethodHandleKind.GetField || kind == MethodHandleKind.GetStatic)
            system.EmitConvSignatureTypeToStackType(fieldType, ilGenerator);
    }

    /// <summary>
    /// Defines the stub that reads or writes a field, which is looked up when the stub is first called.
    /// </summary>
    /// <param name="kind">Whether the stub reads or writes the field, and whether the field is static.</param>
    /// <param name="cpi">The constant that refers to the field.</param>
    /// <returns>A static method. It takes the object, unless the field is static, and then the value, if it writes the field.</returns>
    MethodInfo DefineDynamicFieldStub(MethodHandleKind kind, ConstantPoolItemFieldref<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> cpi)
    {
        TJvmType ret;
        TJvmType[] args;
        switch (kind)
        {
            case MethodHandleKind.GetField:
                ret = cpi.GetFieldType();
                args = new[] { cpi.GetClassType() };
                break;
            case MethodHandleKind.GetStatic:
                ret = cpi.GetFieldType();
                args = Array.Empty<TJvmType>();
                break;
            case MethodHandleKind.PutField:
                ret = system.TypeOfVoid;
                args = new[] { cpi.GetClassType(), cpi.GetFieldType() };
                break;
            case MethodHandleKind.PutStatic:
                ret = system.TypeOfVoid;
                args = new[] { cpi.GetFieldType() };
                break;
            default:
                throw new InvalidOperationException();
        }

        return DefineDynamicStub(kind, cpi, ret, args, false);
    }

    /// <summary>
    /// The method that calls the stub for a method, for all methods of the class.
    /// </summary>
    sealed class DynamicMethodStub
    {

        /// <summary>
        /// The method, or <c>null</c> as long as no code needs it.
        /// </summary>
        internal TJvmMethod Method;

    }

    /// <summary>
    /// Gets the method to call in place of one that is bound at run time. All methods of the class share it.
    /// </summary>
    /// <param name="index">The index of the constant that refers to the method.</param>
    /// <param name="invoke">The opcode of the instruction that calls the method.</param>
    /// <param name="cpi">The constant.</param>
    TJvmMethod GetDynamicMethodWrapper(int index, NormalizedOpCode invoke, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> cpi)
    {
        MethodHandleKind kind;
        switch (invoke)
        {
            case NormalizedOpCode.InvokeInterface:
            case NormalizedOpCode.DynamicInvokeInterface:
                kind = MethodHandleKind.InvokeInterface;
                break;
            case NormalizedOpCode.InvokeStatic:
            case NormalizedOpCode.DynamicInvokeStatic:
            case NormalizedOpCode.PrivilegedInvokeStatic:
                kind = MethodHandleKind.InvokeStatic;
                break;
            case NormalizedOpCode.InvokeVirtual:
            case NormalizedOpCode.DynamicInvokeVirtual:
            case NormalizedOpCode.PrivilegedInvokeVirtual:
                kind = MethodHandleKind.InvokeVirtual;
                break;
            case NormalizedOpCode.InvokeSpecial:
            case NormalizedOpCode.DynamicInvokeSpecial:
                kind = MethodHandleKind.NewInvokeSpecial;
                break;
            case NormalizedOpCode.PrivilegedInvokeSpecial:
                // we don't support calling a base class constructor
                kind = system.IsConstructor(cpi.GetMethod())
                    ? MethodHandleKind.NewInvokeSpecial
                    : MethodHandleKind.InvokeSpecial;
                break;
            default:
                throw new InvalidOperationException();
        }

        bool privileged;
        switch (invoke)
        {
            case NormalizedOpCode.PrivilegedInvokeStatic:
            case NormalizedOpCode.PrivilegedInvokeVirtual:
            case NormalizedOpCode.PrivilegedInvokeSpecial:
                privileged = true;
                break;
            default:
                privileged = false;
                break;
        }

        var stub = compilingClass.GetValue<DynamicMethodStub>(index | ((byte)kind << 24));
        return stub.Method ??= CreateDynamicMethod(kind, cpi, privileged);
    }

    /// <summary>
    /// Creates the method to call in place of one that is bound at run time. Every call to it calls a stub, which looks
    /// the method up when it is first called.
    /// </summary>
    /// <param name="kind">How the method is called. The stub for <see cref="MethodHandleKind.NewInvokeSpecial"/> returns the new object.</param>
    /// <param name="cpi">The constant that refers to the method.</param>
    /// <param name="privileged">Whether the method is looked up with the rights of the class's host.</param>
    TJvmMethod CreateDynamicMethod(MethodHandleKind kind, ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> cpi, bool privileged)
    {
        TJvmType ret;
        TJvmType[] args;
        if (kind == MethodHandleKind.InvokeStatic)
        {
            ret = cpi.GetRetType();
            args = cpi.GetArgTypes();
        }
        else if (kind == MethodHandleKind.NewInvokeSpecial)
        {
            ret = cpi.GetClassType();
            args = cpi.GetArgTypes();
        }
        else
        {
            ret = cpi.GetRetType();
            args = ArrayUtil.Concat(cpi.GetClassType(), cpi.GetArgTypes());
        }

        var stub = DefineDynamicStub(kind, cpi, ret, args, privileged);
        return system.CreateStubMethod(cpi.GetClassType(), cpi.Name, cpi.Signature, cpi.GetRetType(), cpi.GetArgTypes(), kind == MethodHandleKind.InvokeStatic, stub);
    }

    /// <summary>
    /// Defines a stub that looks the member up when it is first called, and calls it through a delegate from then on.
    /// </summary>
    /// <param name="privileged">Whether the member is looked up with the rights of the class's host.</param>
    MethodInfo DefineDynamicStub(MethodHandleKind kind, ConstantPoolItemFMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> cpi, TJvmType ret, TJvmType[] args, bool privileged)
    {
        var ghostTarget = (kind == MethodHandleKind.InvokeSpecial || kind == MethodHandleKind.InvokeVirtual || kind == MethodHandleKind.InvokeInterface) && system.IsGhost(args[0]);
        var delegateType = system.CreateMethodHandleDelegateType(args, ret);
        var fb = compilingClass.DefineMethodHandleInvokeCacheField(delegateType);

        var types = new Type[args.Length];
        for (int i = 0; i < types.Length; i++)
            types[i] = system.TypeAsSignatureType(args[i]);

        if (ghostTarget)
            types[0] = types[0].MakeByRefType();

        var mb = compilingClass.DefineMethodHandleDispatchStub(system.TypeAsSignatureType(ret), types);
        var ilgen = system.CodeEmitterFactory.Create(mb);
        ilgen.Emit(OpCodes.Ldsfld, fb);
        var label = ilgen.DefineLabel();
        ilgen.EmitBrtrue(label);
        ilgen.EmitLdc_I4((int)kind);
        ilgen.Emit(OpCodes.Ldstr, cpi.Class);
        ilgen.Emit(OpCodes.Ldstr, cpi.Name);
        ilgen.Emit(OpCodes.Ldstr, cpi.Signature);
        if (privileged)
            compilingClass.EmitHostCallerID(ilgen);
        else
            compilingClass.EmitCallerID(ilgen, m.IsLambdaFormCompiled);

        ilgen.Emit(OpCodes.Call, system.ByteCodeHelperMethods.DynamicBinderMemberLookup.MakeGenericMethod(delegateType));
        ilgen.Emit(OpCodes.Volatile);
        ilgen.Emit(OpCodes.Stsfld, fb);
        ilgen.MarkLabel(label);
        ilgen.Emit(OpCodes.Ldsfld, fb);

        for (int i = 0; i < args.Length; i++)
        {
            ilgen.EmitLdarg(i);
            if (i == 0 && ghostTarget)
                ilgen.Emit(OpCodes.Ldobj, system.TypeAsSignatureType(args[0]));
        }

        EmitCallDelegateInvokeMethod(ilgen, delegateType);
        ilgen.Emit(OpCodes.Ret);
        ilgen.DoEmit();
        return mb;
    }

}
