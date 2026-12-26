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
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;

#if IMPORTER
using OpCodes = IKVM.Reflection.Emit.OpCodes;
#else
using OpCodes = System.Reflection.Emit.OpCodes;
#endif

namespace IKVM.Runtime;

// 'invokedynamic', and the method handle and method type constants
sealed partial class Compiler<TCompilerSystem, TCompilingClass, TJvmVerifierSystem, TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod>
{

    /// <summary>
    /// Emits an 'invokedynamic': a call to the target of its call site, which the bootstrap method provides when the
    /// instruction is first executed.
    /// </summary>
    /// <param name="cpi">The constant of the call site.</param>
    void EmitInvokeDynamic(ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> cpi)
    {
        var args = cpi.GetArgTypes();
        var temps = new CodeEmitterLocal[args.Length];
        for (int i = args.Length - 1; i >= 0; i--)
        {
            temps[i] = ilGenerator.DeclareLocal(system.TypeAsSignatureType(args[i]));
            ilGenerator.Emit(OpCodes.Stloc, temps[i]);
        }

        var delegateType = system.CreateMethodHandleDelegateType(args, cpi.GetRetType());
        var callSite = compilingClass.DefineIndyCallSite(delegateType, cpi.GetRetType(), (ilgen, site) => EmitBootstrapStub(ilgen, site, cpi, delegateType));
        ilGenerator.Emit(OpCodes.Ldsfld, callSite.Field);
        ilGenerator.Emit(OpCodes.Call, callSite.GetTargetMethod);
        for (int i = 0; i < args.Length; i++)
            ilGenerator.Emit(OpCodes.Ldloc, temps[i]);

        EmitCallDelegateInvokeMethod(ilGenerator, delegateType);
    }

    /// <summary>
    /// Emits a call to the 'Invoke' method of a delegate type, after packing the arguments that the delegate type takes in a
    /// container. The arguments must not be packed already, as those of a bootstrap stub are.
    /// </summary>
    void EmitCallDelegateInvokeMethod(TCodeEmitter ilgen, TClrType delegateType)
    {
        foreach (var constructor in system.GetPackedArgsConstructors(delegateType))
            ilgen.Emit(OpCodes.Newobj, constructor);

        ilgen.Emit(OpCodes.Callvirt, system.GetDelegateInvokeMethod(delegateType));
    }

    /// <summary>
    /// Writes the body of a call site's bootstrap stub: it calls the bootstrap method, links the call site to what that
    /// returns, and calls the call site's target with the stub's own arguments.
    /// </summary>
    void EmitBootstrapStub(TCodeEmitter ilgen, IndyCallSiteDefinition<TClrField, TClrMethod> site, ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> cpi, TClrType delegateType)
    {
        var typeofCallSite = system.TypeAsSignatureType(system.LoadClassCritical("java.lang.invoke.CallSite"));
        var cs = ilgen.DeclareLocal(typeofCallSite);
        var ex = ilgen.DeclareLocal(system.GetCoreType(CoreType.Exception));
        var ok = ilgen.DeclareLocal(system.GetCoreType(CoreType.Boolean));
        var label = ilgen.DefineLabel();
        ilgen.BeginExceptionBlock();

        if (EmitCallBootstrapMethod(cpi, ilgen, ok))
        {
            ilgen.Emit(OpCodes.Isinst, typeofCallSite);
            ilgen.Emit(OpCodes.Stloc, cs);
        }

        ilgen.EmitLeave(label);
        ilgen.BeginCatchBlock(system.GetCoreType(CoreType.Exception));
        ilgen.Emit(OpCodes.Stloc, ex);
        ilgen.Emit(OpCodes.Ldloc, ok);
        var label2 = ilgen.DefineLabel();
        ilgen.EmitBrtrue(label2);
        ilgen.Emit(OpCodes.Rethrow);
        ilgen.MarkLabel(label2);
        ilgen.EmitLeave(label);
        ilgen.EndExceptionBlock();
        ilgen.MarkLabel(label);
        ilgen.Emit(OpCodes.Ldsflda, site.Field);
        ilgen.Emit(OpCodes.Ldloc, cs);
        ilgen.Emit(OpCodes.Ldloc, ex);

        if (HasUnloadable(cpi.GetArgTypes(), cpi.GetRetType()))
        {
            ilgen.Emit(OpCodes.Ldstr, cpi.Signature);
            compilingClass.EmitCallerID(ilgen, m.IsLambdaFormHidden);
            ilgen.Emit(OpCodes.Call, system.GetHelperMethod(GenericHelperMethod.DynamicLinkIndyCallSite, delegateType));
        }
        else
        {
            ilgen.Emit(OpCodes.Call, system.GetHelperMethod(GenericHelperMethod.LinkIndyCallSite, delegateType));
        }

        ilgen.Emit(OpCodes.Ldsfld, site.Field);
        ilgen.Emit(OpCodes.Call, site.GetTargetMethod);

        for (int i = 0; i < site.StubParameterCount; i++)
            ilgen.EmitLdarg(i);
        ilgen.Emit(OpCodes.Callvirt, system.GetDelegateInvokeMethod(delegateType));
        ilgen.Emit(OpCodes.Ret);
    }

    /// <summary>
    /// Emits the call of the bootstrap method of a call site, with the lookup object of the class, the name and the
    /// type of the call site, and the static arguments.
    /// </summary>
    /// <param name="cpi">The constant of the call site.</param>
    /// <param name="ok">A 'bool' local that the code sets to true when an exception from then on has to be wrapped in a 'BootstrapMethodError', which the call site throws each time. Before that, an exception is thrown as it is.</param>
    /// <returns><c>true</c> if the code leaves the result of the bootstrap method on the stack, or <c>false</c> if it throws an exception instead, because the method can't be called.</returns>
    bool EmitCallBootstrapMethod(ConstantPoolItemInvokeDynamic<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> cpi, TCodeEmitter ilgen, CodeEmitterLocal ok)
    {
        var methodLookup = system.GetMethod(system.LoadClassCritical("java.lang.invoke.MethodHandles"), "lookup", "()Ljava.lang.invoke.MethodHandles$Lookup;", false);
        system.EnsureLinked(methodLookup, LoadMode.Link);

        var bsm = classFile.GetBootstrapMethod(cpi.BootstrapMethod);
        if (3 + bsm.Arguments.Count > 255)
        {
            system.EmitThrow(system.LoadClassCritical("java.lang.BootstrapMethodError"), ilgen, "too many bootstrap method arguments");
            return false;
        }

        var mh = classFile.GetConstantPoolConstantMethodHandle(bsm.Method);
        var mw = mh.Member as TJvmMethod;
        switch (mh.Kind)
        {
            case MethodHandleKind.InvokeStatic:
                if (mw != null && !system.IsStatic(mw))
                    goto default;
                break;
            case MethodHandleKind.NewInvokeSpecial:
                if (mw != null && !system.IsConstructor(mw))
                    goto default;
                break;
            default:
                // to throw the right exception, we have to resolve the MH constant here
                EmitLoadMethodHandle(ilgen, bsm.Method);
                ilgen.Emit(OpCodes.Pop);
                ilgen.EmitLdc_I4(1);
                ilgen.Emit(OpCodes.Stloc, ok);
                system.EmitThrow(system.LoadClassCritical("java.lang.invoke.WrongMethodTypeException"), ilgen);
                return false;
        }

        if (mw == null)
        {
            // to throw the right exception (i.e. without wrapping it in a BootstrapMethodError), we have to resolve the MH constant here
            EmitLoadMethodHandle(ilgen, bsm.Method);
            ilgen.Emit(OpCodes.Pop);
            if (mh.MemberConstantPoolItem is ConstantPoolItemMI<TJvmLinkerSystem, TJvmType, TJvmMember, TJvmField, TJvmMethod> cpiMI)
            {
                mw = CreateDynamicMethod(mh.Kind, cpiMI, false);
            }
            else
            {
                ilgen.EmitLdc_I4(1);
                ilgen.Emit(OpCodes.Stloc, ok);
                system.EmitThrow(system.LoadClassCritical("java.lang.invoke.WrongMethodTypeException"), ilgen);
                return false;
            }
        }

        var parameters = system.GetParameters(mw);
        int extraArgs = parameters.Length - 3;
        int fixedArgs;
        int varArgs;
        if (extraArgs == 1 && system.IsArray(parameters[3]) && system.GetElementType(parameters[3]) == system.TypeOfJavaLangObject)
        {
            fixedArgs = 0;
            varArgs = bsm.Arguments.Count - fixedArgs;
        }
        else if (extraArgs != bsm.Arguments.Count)
        {
            ilgen.EmitLdc_I4(1);
            ilgen.Emit(OpCodes.Stloc, ok);
            system.EmitThrow(system.LoadClassCritical("java.lang.invoke.WrongMethodTypeException"), ilgen);
            return false;
        }
        else
        {
            fixedArgs = extraArgs;
            varArgs = -1;
        }

        compilingClass.EmitCallerID(ilgen, m.IsLambdaFormCompiled);
        system.EmitCall(methodLookup, ilgen);
        ilgen.Emit(OpCodes.Ldstr, cpi.Name);
        system.EmitConvStackTypeToSignatureType(parameters[1], ilgen, system.TypeOfJavaLangString);

        if (HasUnloadable(cpi.GetArgTypes(), cpi.GetRetType()))
        {
            // the cache is useless since we only run once, so we use a local
            ilgen.Emit(OpCodes.Ldloca, ilgen.DeclareLocal(system.TypeAsSignatureType(system.TypeOfJavaLangInvokeMethodType)));
            ilgen.Emit(OpCodes.Ldstr, cpi.Signature);
            compilingClass.EmitCallerID(ilgen, m.IsLambdaFormCompiled);
            ilgen.Emit(OpCodes.Call, system.GetHelperMethod(HelperMethod.DynamicLoadMethodType));
        }
        else
        {
            ilgen.Emit(OpCodes.Call, system.GetHelperMethod(GenericHelperMethod.LoadMethodType, system.CreateDelegateTypeForLoadConstant(cpi.GetArgTypes(), cpi.GetRetType())));
        }

        system.EmitConvStackTypeToSignatureType(parameters[2], ilgen, system.TypeOfJavaLangInvokeMethodType);

        for (int i = 0; i < fixedArgs; i++)
            EmitExtraArg(ilgen, bsm, i, parameters[i + 3], ok);

        if (varArgs >= 0)
        {
            ilgen.EmitLdc_I4(varArgs);
            var elemType = system.GetElementType(parameters[parameters.Length - 1]);
            ilgen.Emit(OpCodes.Newarr, system.TypeAsArrayType(elemType));
            for (int i = 0; i < varArgs; i++)
            {
                ilgen.Emit(OpCodes.Dup);
                ilgen.EmitLdc_I4(i);
                EmitExtraArg(ilgen, bsm, i + fixedArgs, elemType, ok);
                ilgen.Emit(OpCodes.Stelem_Ref);
            }
        }
        ilgen.EmitLdc_I4(1);
        ilgen.Emit(OpCodes.Stloc, ok);

        if (system.IsConstructor(mw))
            system.EmitNewobj(mw, ilgen);
        else
            system.EmitCall(mw, ilgen);

        return true;
    }

    /// <summary>
    /// Loads a static argument of the bootstrap method, converted to the type of the parameter that it is passed to.
    /// </summary>
    /// <param name="bootstrapMethod">The bootstrap method with its static arguments.</param>
    /// <param name="index">The index of the static argument.</param>
    /// <param name="targetType">The type of the parameter, or the element type of the array in which the arguments are passed.</param>
    /// <param name="wrapException">The local that <see cref="EmitCallBootstrapMethod"/> calls 'ok'. The code sets it while it converts the argument, because an exception from the conversion has to be wrapped, but not one from loading the constant.</param>
    void EmitExtraArg(TCodeEmitter ilgen, BootstrapMethod bootstrapMethod, int index, TJvmType targetType, CodeEmitterLocal wrapException)
    {
        var constant = bootstrapMethod.Arguments[index];
        EmitLoadConstant(ilgen, constant);

        var constType = classFile.GetConstantPoolConstantType(constant) switch
        {
            ConstantType.Integer => system.TypeOfInt,
            ConstantType.Long => system.TypeOfLong,
            ConstantType.Float => system.TypeOfFloat,
            ConstantType.Double => system.TypeOfDouble,
            ConstantType.Class => system.TypeOfJavaLangClass,
            ConstantType.String => system.TypeOfJavaLangString,
            ConstantType.MethodHandle => system.TypeOfJavaLangInvokeMethodHandle,
            ConstantType.MethodType => system.TypeOfJavaLangInvokeMethodType,
            _ => throw new InvalidOperationException(),
        };

        if (constType != targetType)
        {
            ilgen.EmitLdc_I4(1);
            ilgen.Emit(OpCodes.Stloc, wrapException);

            if (system.IsPrimitive(constType))
            {
                var wrapper = GetWrapperType(constType, out var dummy);
                system.EmitCall(system.GetMethod(wrapper, "valueOf", "(" + system.GetSignatureName(constType) + ")" + system.GetSignatureName(wrapper), false), ilgen);
            }

            if (system.IsUnloadable(targetType))
            {
                // do nothing
            }
            else if (system.IsPrimitive(targetType))
            {
                var wrapper = GetWrapperType(targetType, out var unbox);
                ilgen.Emit(OpCodes.Castclass, system.TypeAsBaseType(wrapper));
                system.EmitCallvirt(system.GetMethod(wrapper, unbox, "()" + system.GetSignatureName(targetType), false), ilgen);
            }
            else if (!system.IsAssignableTo(constType, targetType))
            {
                ilgen.Emit(OpCodes.Castclass, system.TypeAsBaseType(targetType));
            }

            system.EmitConvStackTypeToSignatureType(targetType, ilgen, targetType);
            ilgen.EmitLdc_I4(0);
            ilgen.Emit(OpCodes.Stloc, wrapException);
        }
    }

    /// <summary>
    /// Gets the class that wraps the primitive type <paramref name="tw"/>, which has to be 'int', 'long', 'float' or
    /// 'double'.
    /// </summary>
    /// <param name="unbox">The name of the method that gets the primitive value from an object of the class, such as 'intValue'.</param>
    TJvmType GetWrapperType(TJvmType tw, out string unbox)
    {
        if (tw == system.TypeOfInt)
        {
            unbox = "intValue";
            return system.LoadClassCritical("java.lang.Integer");
        }
        else if (tw == system.TypeOfLong)
        {
            unbox = "longValue";
            return system.LoadClassCritical("java.lang.Long");
        }
        else if (tw == system.TypeOfFloat)
        {
            unbox = "floatValue";
            return system.LoadClassCritical("java.lang.Float");
        }
        else if (tw == system.TypeOfDouble)
        {
            unbox = "doubleValue";
            return system.LoadClassCritical("java.lang.Double");
        }
        else
        {
            throw new InvalidOperationException();
        }
    }

    /// <summary>
    /// Loads a method handle constant, a 'java.lang.invoke.MethodHandle'. The code resolves the constant when it is
    /// first used.
    /// </summary>
    void EmitLoadMethodHandle(TCodeEmitter ilgen, MethodHandleConstantHandle handle)
    {
        var mh = classFile.GetConstantPoolConstantMethodHandle(handle);
        ilgen.Emit(OpCodes.Ldsflda, compilingClass.GetMethodHandleCacheField(handle));
        ilgen.EmitLdc_I4((int)mh.Kind);
        ilgen.Emit(OpCodes.Ldstr, mh.Class);
        ilgen.Emit(OpCodes.Ldstr, mh.Name);
        ilgen.Emit(OpCodes.Ldstr, mh.Signature);
        compilingClass.EmitCallerID(ilgen, m.IsLambdaFormCompiled);
        ilgen.Emit(OpCodes.Call, system.GetHelperMethod(HelperMethod.DynamicLoadMethodHandle));
    }

    /// <summary>
    /// Loads a method type constant, a 'java.lang.invoke.MethodType'. If it names a type that could not be loaded, the
    /// code resolves the constant when it is first used.
    /// </summary>
    void EmitLoadMethodType(TCodeEmitter ilgen, MethodTypeConstantHandle handle)
    {
        var cpi = classFile.GetConstantPoolConstantMethodType(handle);
        if (HasUnloadable(cpi.GetArgTypes(), cpi.GetRetType()))
        {
            ilgen.Emit(OpCodes.Ldsflda, compilingClass.GetMethodTypeCacheField(handle));
            ilgen.Emit(OpCodes.Ldstr, cpi.Signature);
            compilingClass.EmitCallerID(ilgen, m.IsLambdaFormCompiled);
            ilgen.Emit(OpCodes.Call, system.GetHelperMethod(HelperMethod.DynamicLoadMethodType));
        }
        else
        {
            ilgen.Emit(OpCodes.Ldsfld, compilingClass.GetMethodTypeField(handle));
        }
    }

}
