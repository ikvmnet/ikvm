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
using System.Diagnostics;

using IKVM.Attributes;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

/// <summary>
/// The method through which a signature polymorphic method of <c>java.lang.invoke.MethodHandle</c> is called: every call
/// becomes a call to a delegate with the signature of the call.
/// </summary>
sealed class RuntimeMethodHandleJavaMethod : RuntimeJavaMethod
{

    readonly RuntimeByteCodeJavaType.FinishContext _finish;
    readonly bool _lambdaFormCompiled;

    internal RuntimeMethodHandleJavaMethod(RuntimeByteCodeJavaType.FinishContext finish, string name, string signature, RuntimeJavaType returnType, RuntimeJavaType[] args, bool lambdaFormCompiled) :
        base(finish.Context.JavaBase.TypeOfJavaLangInvokeMethodHandle, name, signature, null, returnType, args, Modifiers.Public, MemberFlags.None)
    {
        _finish = finish;
        _lambdaFormCompiled = lambdaFormCompiled;
    }

    static bool HasUnloadable(RuntimeJavaType[] args, RuntimeJavaType ret)
    {
        RuntimeJavaType tw = ret;
        for (int i = 0; !tw.IsUnloadable && i < args.Length; i++)
        {
            tw = args[i];
        }
        return tw.IsUnloadable;
    }

    static void ToBasic(RuntimeJavaType tw, CodeEmitter ilgen)
    {
        if (tw.IsNonPrimitiveValueType)
            tw.EmitBox(ilgen);
        else if (tw.IsGhost)
            tw.EmitConvSignatureTypeToStackType(ilgen);
    }

    static void FromBasic(RuntimeJavaType tw, CodeEmitter ilgen)
    {
        if (tw.IsNonPrimitiveValueType)
        {
            tw.EmitUnbox(ilgen);
        }
        else if (tw.IsGhost)
        {
            tw.EmitConvStackTypeToSignatureType(ilgen, null);
        }
        else if (!tw.IsPrimitive && tw != ilgen.Context.JavaBase.TypeOfJavaLangObject)
        {
            tw.EmitCheckcast(ilgen);
        }
    }

    internal override void EmitCall(CodeEmitter ilgen)
    {
        Debug.Assert(Name == "linkToVirtual" || Name == "linkToStatic" || Name == "linkToSpecial" || Name == "linkToInterface");
        EmitLinkToCall(ilgen.Context, ilgen, GetParameters(), ReturnType);
    }

    internal static void EmitLinkToCall(RuntimeContext context, CodeEmitter ilgen, RuntimeJavaType[] args, RuntimeJavaType retType)
    {
#if !FIRST_PASS && !IMPORTER
        var temps = new CodeEmitterLocal[args.Length];
        for (int i = args.Length - 1; i > 0; i--)
        {
            temps[i] = ilgen.DeclareLocal(context.MethodHandleUtil.AsBasicType(args[i]));
            ToBasic(args[i], ilgen);
            ilgen.Emit(OpCodes.Stloc, temps[i]);
        }
        temps[0] = ilgen.DeclareLocal(args[0].TypeAsSignatureType);
        ilgen.Emit(OpCodes.Stloc, temps[0]);

        Array.Resize(ref args, args.Length - 1);
        var delegateType = context.MethodHandleUtil.CreateMemberWrapperDelegateType(args, retType);
        ilgen.Emit(OpCodes.Ldloc, temps[args.Length]);
        ilgen.Emit(OpCodes.Ldfld, typeof(global::java.lang.invoke.MemberName).GetField("vmtarget", BindingFlags.Instance | BindingFlags.NonPublic));
        ilgen.Emit(OpCodes.Castclass, delegateType);
        for (int i = 0; i < args.Length; i++)
            ilgen.Emit(OpCodes.Ldloc, temps[i]);

        context.MethodHandleUtil.EmitCallDelegateInvokeMethod(ilgen, delegateType);
        FromBasic(retType, ilgen);
#else
        throw new InvalidOperationException();
#endif
    }

    void EmitInvokeExact(CodeEmitter ilgen)
    {
        var args = GetParameters();
        var temps = new CodeEmitterLocal[args.Length];
        for (int i = args.Length - 1; i >= 0; i--)
        {
            temps[i] = ilgen.DeclareLocal(args[i].TypeAsSignatureType);
            ilgen.Emit(OpCodes.Stloc, temps[i]);
        }

        var delegateType = ilgen.Context.MethodHandleUtil.CreateMethodHandleDelegateType(args, ReturnType);
        if (HasUnloadable(GetParameters(), ReturnType))
        {
            // TODO consider sharing the cache for the same signatures
            ilgen.Emit(OpCodes.Ldsflda, _finish.DefineDynamicMethodTypeCacheField());
            ilgen.Emit(OpCodes.Ldstr, Signature);
            _finish.EmitCallerID(ilgen, _lambdaFormCompiled);
            ilgen.Emit(OpCodes.Call, ilgen.Context.ByteCodeHelperMethods.DynamicLoadMethodType);
            ilgen.Emit(OpCodes.Call, ilgen.Context.ByteCodeHelperMethods.LoadMethodType.MakeGenericMethod(delegateType));
            ilgen.Emit(OpCodes.Call, ilgen.Context.ByteCodeHelperMethods.DynamicEraseInvokeExact);
        }

        var mi = ilgen.Context.ByteCodeHelperMethods.GetDelegateForInvokeExact.MakeGenericMethod(delegateType);
        ilgen.Emit(OpCodes.Call, mi);
        for (int i = 0; i < args.Length; i++)
            ilgen.Emit(OpCodes.Ldloc, temps[i]);

        ilgen.Context.MethodHandleUtil.EmitCallDelegateInvokeMethod(ilgen, delegateType);
    }

    void EmitInvokeMaxArity(CodeEmitter ilgen)
    {
        var args = GetParameters();
        var temps = new CodeEmitterLocal[args.Length];
        for (int i = args.Length - 1; i >= 0; i--)
        {
            temps[i] = ilgen.DeclareLocal(args[i].TypeAsSignatureType);
            ilgen.Emit(OpCodes.Stloc, temps[i]);
        }

        var delegateType = _finish.Context.MethodHandleUtil.CreateMethodHandleDelegateType(args, ReturnType);
        ilgen.Emit(OpCodes.Call, _finish.Context.ByteCodeHelperMethods.LoadMethodType.MakeGenericMethod(delegateType));
        _finish.Context.JavaBase.TypeOfJavaLangInvokeMethodHandle.GetMethod("asType", "(Ljava.lang.invoke.MethodType;)Ljava.lang.invoke.MethodHandle;", false).EmitCallvirt(ilgen);
        var mi = _finish.Context.ByteCodeHelperMethods.GetDelegateForInvokeExact.MakeGenericMethod(delegateType);
        ilgen.Emit(OpCodes.Call, mi);
        for (int i = 0; i < args.Length; i++)
            ilgen.Emit(OpCodes.Ldloc, temps[i]);

        _finish.Context.MethodHandleUtil.EmitCallDelegateInvokeMethod(ilgen, delegateType);
    }

    void EmitInvoke(CodeEmitter ilgen)
    {
        if (GetParameters().Length >= 127 && _finish.Context.MethodHandleUtil.SlotCount(GetParameters()) >= 254)
        {
            EmitInvokeMaxArity(ilgen);
            return;
        }

        var args = ArrayUtil.Concat(_finish.Context.JavaBase.TypeOfJavaLangInvokeMethodHandle, GetParameters());
        var temps = new CodeEmitterLocal[args.Length];
        for (int i = args.Length - 1; i >= 0; i--)
        {
            temps[i] = ilgen.DeclareLocal(args[i].TypeAsSignatureType);
            ilgen.Emit(OpCodes.Stloc, temps[i]);
        }

        var delegateType = _finish.Context.MethodHandleUtil.CreateMethodHandleDelegateType(args, ReturnType);
        var mi = ilgen.Context.ByteCodeHelperMethods.GetDelegateForInvoke.MakeGenericMethod(delegateType);

        var typeofInvokeCache = _finish.Context.Resolver.ResolveRuntimeType("IKVM.Runtime.InvokeCache`1").AsReflection();
        var fb = _finish.DefineMethodHandleInvokeCacheField(typeofInvokeCache.MakeGenericType(delegateType));
        ilgen.Emit(OpCodes.Ldloc, temps[0]);
        if (HasUnloadable(GetParameters(), ReturnType))
        {
            // TODO consider sharing the cache for the same signatures
            ilgen.Emit(OpCodes.Ldsflda, _finish.DefineDynamicMethodTypeCacheField());
            ilgen.Emit(OpCodes.Ldstr, Signature);
            _finish.EmitCallerID(ilgen, _lambdaFormCompiled);
            ilgen.Emit(OpCodes.Call, ilgen.Context.ByteCodeHelperMethods.DynamicLoadMethodType);
        }
        else
        {
            ilgen.Emit(OpCodes.Ldnull);
        }
        ilgen.Emit(OpCodes.Ldsflda, fb);
        ilgen.Emit(OpCodes.Call, mi);
        for (int i = 0; i < args.Length; i++)
            ilgen.Emit(OpCodes.Ldloc, temps[i]);

        _finish.Context.MethodHandleUtil.EmitCallDelegateInvokeMethod(ilgen, delegateType);
    }

    void EmitInvokeBasic(CodeEmitter ilgen)
    {
        EmitInvokeBasic(_finish.Context, ilgen, GetParameters(), ReturnType, true);
        FromBasic(ReturnType, ilgen);
    }

    internal static void EmitInvokeBasic(RuntimeContext context, CodeEmitter ilgen, RuntimeJavaType[] args, RuntimeJavaType retType, bool toBasic)
    {
        args = ArrayUtil.Concat(context.JavaBase.TypeOfJavaLangInvokeMethodHandle, args);

        var temps = new CodeEmitterLocal[args.Length];
        for (int i = args.Length - 1; i > 0; i--)
        {
            temps[i] = ilgen.DeclareLocal(context.MethodHandleUtil.AsBasicType(args[i]));
            if (toBasic)
                ToBasic(args[i], ilgen);

            ilgen.Emit(OpCodes.Stloc, temps[i]);
        }
        temps[0] = ilgen.DeclareLocal(args[0].TypeAsSignatureType);
        ilgen.Emit(OpCodes.Stloc, temps[0]);
        var delegateType = context.MethodHandleUtil.CreateMemberWrapperDelegateType(args, retType);
        var mi = context.ByteCodeHelperMethods.GetDelegateForInvokeBasic.MakeGenericMethod(delegateType);
        ilgen.Emit(OpCodes.Ldloc, temps[0]);
        ilgen.Emit(OpCodes.Call, mi);
        for (int i = 0; i < args.Length; i++)
            ilgen.Emit(OpCodes.Ldloc, temps[i]);

        context.MethodHandleUtil.EmitCallDelegateInvokeMethod(ilgen, delegateType);
    }

    internal override void EmitCallvirt(CodeEmitter ilgen)
    {
        switch (Name)
        {
            case "invokeExact":
                EmitInvokeExact(ilgen);
                break;
            case "invoke":
                EmitInvoke(ilgen);
                break;
            case "invokeBasic":
                EmitInvokeBasic(ilgen);
                break;
            default:
                throw new InvalidOperationException();
        }
    }

    internal override void EmitNewobj(CodeEmitter ilgen)
    {
        throw new InvalidOperationException();
    }

}
