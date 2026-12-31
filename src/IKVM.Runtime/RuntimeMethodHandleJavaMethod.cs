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

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="finish">The class that is being written, whose code makes the call.</param>
    /// <param name="name">The name of the method, such as <c>invokeExact</c>.</param>
    /// <param name="signature">The descriptor of the call.</param>
    /// <param name="returnType">The return type of the call.</param>
    /// <param name="args">The parameter types of the call.</param>
    /// <param name="lambdaFormCompiled">Whether the calling method is that of a compiled lambda form, whose caller has to be found at run time.</param>
    internal RuntimeMethodHandleJavaMethod(RuntimeByteCodeJavaType.FinishContext finish, string name, string signature, RuntimeJavaType returnType, RuntimeJavaType[] args, bool lambdaFormCompiled) :
        base(finish.Context.JavaBase.TypeOfJavaLangInvokeMethodHandle, name, signature, null, returnType, args, Modifiers.Public, MemberFlags.None)
    {
        _finish = finish;
        _lambdaFormCompiled = lambdaFormCompiled;
    }

    /// <summary>
    /// Gets whether the return type or any of the parameter types could not be loaded.
    /// </summary>
    static bool HasUnloadable(RuntimeJavaType[] args, RuntimeJavaType ret)
    {
        RuntimeJavaType tw = ret;
        for (int i = 0; !tw.IsUnloadable && i < args.Length; i++)
        {
            tw = args[i];
        }
        return tw.IsUnloadable;
    }

    /// <summary>
    /// Converts the value on the stack from the signature type of <paramref name="tw"/> to its basic type.
    /// </summary>
    /// <remarks>
    /// The basic types of the JDK are <c>java.lang.Object</c>, which stands for every reference type, <c>int</c>,
    /// <c>long</c>, <c>float</c>, <c>double</c> and <c>void</c>. The smaller integral types and <c>boolean</c> become
    /// <c>int</c>, which their values already are on the stack.
    /// </remarks>
    static void ToBasic(RuntimeJavaType tw, CodeEmitter ilgen)
    {
        if (tw.IsNonPrimitiveValueType)
            tw.EmitBox(ilgen);
        else if (tw.IsGhost)
            tw.EmitConvSignatureTypeToStackType(ilgen);
    }

    /// <summary>
    /// Converts the value on the stack from the basic type of <paramref name="tw"/> to its signature type, and casts it
    /// if it is a reference.
    /// </summary>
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

    /// <summary>
    /// Emits a call to a static method: <c>linkToVirtual</c>, <c>linkToStatic</c>, <c>linkToSpecial</c> or
    /// <c>linkToInterface</c>.
    /// </summary>
    internal override void EmitCall(CodeEmitter ilgen)
    {
        Debug.Assert(Name == "linkToVirtual" || Name == "linkToStatic" || Name == "linkToSpecial" || Name == "linkToInterface");
        EmitLinkToCall(ilgen.Context, ilgen, GetParameters(), ReturnType);
    }

    /// <summary>
    /// Emits a call to one of the <c>linkTo</c> methods, which call the method that their last argument, a
    /// <c>java.lang.invoke.MemberName</c>, stands for, and pass the other arguments to it.
    /// </summary>
    /// <remarks>
    /// The code calls the delegate in the field <c>vmtarget</c> of the member name, whose parameters have basic types.
    /// Only lambda forms use these methods, and the JDK compiles them at run time, so the importer does not support
    /// them.
    /// </remarks>
    /// <param name="args">The parameter types of the <c>linkTo</c> method, the last of which is that of the member name.</param>
    /// <param name="retType">The return type of the <c>linkTo</c> method.</param>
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

    /// <summary>
    /// Emits a call to <c>invokeExact</c>, which throws an exception if the type of the method handle is not that of
    /// the call.
    /// </summary>
    /// <remarks>
    /// The code gets a delegate with the signature of the call from the method handle. If a type of the call could not
    /// be loaded, the delegate has <c>object</c> in its place. The code then loads the types of the call at run time,
    /// checks that they are those of the method handle, and converts the method handle to the type of the delegate.
    /// </remarks>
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

    /// <summary>
    /// Emits a call to <c>invoke</c> that has too many arguments for <see cref="EmitInvoke"/>.
    /// </summary>
    /// <remarks>
    /// <see cref="EmitInvoke"/> may call the method handle through another one, which takes it as an additional
    /// argument. The JVM does not allow that many. So the code converts the method handle to the type of the call with
    /// <c>asType</c>, and then calls it as <c>invokeExact</c> does.
    /// </remarks>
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

    /// <summary>
    /// Emits a call to <c>invoke</c>, which converts the arguments and the result if the method handle has another type
    /// than the call.
    /// </summary>
    /// <remarks>
    /// The code gets a delegate with the signature of the call for the method handle. A static field, of which every
    /// call has its own, keeps the delegate for the type of the first method handle that is called.
    /// </remarks>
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

        var typeofInvokeCache = _finish.Context.Resolver.ResolveRuntimeType("IKVM.Runtime.InvokeCache`1");
        var fb = _finish.DefineInvokeCacheField(typeofInvokeCache.MakeGenericType(delegateType), [.. args, ReturnType]);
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

    /// <summary>
    /// Emits a call to <c>invokeBasic</c>, and converts the result from its basic type.
    /// </summary>
    void EmitInvokeBasic(CodeEmitter ilgen)
    {
        EmitInvokeBasic(_finish.Context, ilgen, GetParameters(), ReturnType, true);
        FromBasic(ReturnType, ilgen);
    }

    /// <summary>
    /// Emits a call to <c>invokeBasic</c>, which calls a method handle with basic types and does not check its type.
    /// The result is left on the stack in its basic type.
    /// </summary>
    /// <param name="args">The parameter types of the call, without the method handle.</param>
    /// <param name="retType">The return type of the call.</param>
    /// <param name="toBasic">Whether the arguments on the stack still have to be converted to their basic types.</param>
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

    /// <summary>
    /// Emits a call to an instance method: <c>invokeExact</c>, <c>invoke</c> or <c>invokeBasic</c>.
    /// </summary>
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

    /// <summary>
    /// Not supported, because none of the methods is a constructor.
    /// </summary>
    /// <exception cref="InvalidOperationException">Always.</exception>
    internal override void EmitNewobj(CodeEmitter ilgen)
    {
        throw new InvalidOperationException();
    }

}
