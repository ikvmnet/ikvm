/*
  Copyright (C) 2002-2014 Jeroen Frijters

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
using System.Linq;
using System.Threading;

using IKVM.Attributes;
using IKVM.CoreLib.Diagnostics;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;

#if IMPORTER || EXPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime
{

    abstract class RuntimeJavaMethod : RuntimeJavaMember
    {

        MethodBase method;

        /// <summary>
        /// The method as it was defined. Unlike <see cref="method"/>, this remains the builder when <see cref="ResolveMethod"/> has been called.
        /// </summary>
        MethodBase definedMethod;

        string[] declaredExceptions;
        RuntimeJavaType returnTypeWrapper;
        RuntimeJavaType[] parameterTypeWrappers;

#if !IMPORTER && !FIRST_PASS && !EXPORTER
        volatile java.lang.reflect.Executable reflectionMethod;
#endif

#if EMITTERS

        internal virtual void EmitCall(CodeEmitter ilgen)
        {
            throw new InvalidOperationException();
        }

        internal virtual void EmitCallvirt(CodeEmitter ilgen)
        {
            throw new InvalidOperationException();
        }

        internal virtual void EmitCallvirtReflect(CodeEmitter ilgen)
        {
            EmitCallvirt(ilgen);
        }

        internal virtual void EmitNewobj(CodeEmitter ilgen)
        {
            throw new InvalidOperationException();
        }

        internal virtual bool EmitIntrinsic(EmitIntrinsicContext context)
        {
            return context.Context.Context.Intrinsics.Emit(context);
        }

#endif // EMITTERS

        internal virtual bool IsDynamicOnly => false;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="declaringType"></param>
        /// <param name="name"></param>
        /// <param name="sig"></param>
        /// <param name="method"></param>
        /// <param name="returnType"></param>
        /// <param name="parameterTypes"></param>
        /// <param name="modifiers"></param>
        /// <param name="flags"></param>
        internal RuntimeJavaMethod(RuntimeJavaType declaringType, string name, string sig, MethodBase method, RuntimeJavaType returnType, RuntimeJavaType[] parameterTypes, Modifiers modifiers, MemberFlags flags) :
            base(declaringType, name, sig, modifiers, flags)
        {
            Profiler.Count("MethodWrapper");

            this.method = this.definedMethod = method;
            Debug.Assert(((returnType == null) == (parameterTypes == null)) || (returnType == declaringType.Context.PrimitiveJavaTypeFactory.VOID));
            this.returnTypeWrapper = returnType;
            this.parameterTypeWrappers = parameterTypes;
            if (DeclaringType.Context.Intrinsics.IsIntrinsic(this))
                SetIntrinsicFlag();

            UpdateNonPublicTypeInSignatureFlag();
        }

        void UpdateNonPublicTypeInSignatureFlag()
        {
            if ((IsPublic || IsProtected) && (returnTypeWrapper != null && parameterTypeWrappers != null) && !(this is RuntimeAccessStubJavaMethod) && !(this is RuntimeConstructorAccessStubJavaMethod))
            {
                if (!returnTypeWrapper.IsPublic && !returnTypeWrapper.IsUnloadable)
                {
                    SetNonPublicTypeInSignatureFlag();
                }
                else
                {
                    foreach (RuntimeJavaType tw in parameterTypeWrappers)
                    {
                        if (!tw.IsPublic && !tw.IsUnloadable)
                        {
                            SetNonPublicTypeInSignatureFlag();
                            break;
                        }
                    }
                }
            }
        }

        /// <summary>
        /// Sets the declared exceptions for the method.
        /// </summary>
        /// <param name="exceptions"></param>
        internal void SetDeclaredExceptions(string[] exceptions)
        {
            declaredExceptions = exceptions != null && exceptions.Length > 0 ? (string[])exceptions.Clone() : Array.Empty<string>();
        }

        /// <summary>
        /// Gest the declared exceptions for the method.
        /// </summary>
        /// <returns></returns>
        internal string[] GetDeclaredExceptions()
        {
            return declaredExceptions;
        }

#if !IMPORTER && !EXPORTER

        internal java.lang.reflect.Executable ToMethodOrConstructor(bool copy)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            var method = reflectionMethod;
            if (method == null)
            {
                Link();

                var loader = DeclaringType.ClassLoader;
                var argTypes = GetParameters();
                var parameterTypes = new java.lang.Class[argTypes.Length];
                for (int i = 0; i < argTypes.Length; i++)
                    parameterTypes[i] = argTypes[i].EnsureLoadable(loader).ClassObject;

                var checkedExceptions = GetExceptions();
                if (IsConstructor)
                {
                    method = new java.lang.reflect.Constructor(
                        DeclaringType.ClassObject,
                        parameterTypes,
                        checkedExceptions,
                        (int)Modifiers | (IsInternal ? 0x40000000 : 0),
                        Array.IndexOf(DeclaringType.GetMethods(), this),
                        DeclaringType.GetGenericMethodSignature(this),
                        null,
                        null
                    );
                }
                else
                {
                    method = new java.lang.reflect.Method(
                        DeclaringType.ClassObject,
                        Name,
                        parameterTypes,
                        ReturnType.EnsureLoadable(loader).ClassObject,
                        checkedExceptions,
                        (int)Modifiers | (IsInternal ? 0x40000000 : 0),
                        Array.IndexOf(DeclaringType.GetMethods(), this),
                        DeclaringType.GetGenericMethodSignature(this),
                        null,
                        null,
                        null
                    );
                }

                Interlocked.CompareExchange(ref reflectionMethod, method, null);
                method = reflectionMethod;
            }

            if (copy)
            {
                if (method is java.lang.reflect.Constructor ctor)
                    return ctor.copy();
                else
                    return ((java.lang.reflect.Method)method).copy();
            }

            return method;
#endif
        }


#if !FIRST_PASS

        java.lang.Class[] GetExceptions()
        {
            var classes = declaredExceptions;
            var types = Type.EmptyTypes;
            if (classes == null)
            {
                // NOTE if method is a MethodBuilder, GetCustomAttributes doesn't work (and if
                // the method had any declared exceptions, the declaredExceptions field would have
                // been set)
                if (method != null && method is not MethodBuilder)
                {
                    var attr = DeclaringType.Context.AttributeHelper.GetThrows(method);
                    if (attr != null)
                    {
                        classes = attr.classes;
                        types = attr.types;
                    }
                }
            }

            if (classes != null)
            {
                var array = new java.lang.Class[classes.Length];
                for (int i = 0; i < classes.Length; i++)
                    array[i] = DeclaringType.ClassLoader.LoadClassByName(classes[i]).ClassObject;

                return array;
            }
            else
            {
                var array = new java.lang.Class[types.Length];
                for (int i = 0; i < types.Length; i++)
                    array[i] = types[i];

                return array;
            }
        }

#endif // !FIRST_PASS

        internal static RuntimeJavaMethod FromExecutable(java.lang.reflect.Executable executable)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            return RuntimeJavaType.FromClass(executable.getDeclaringClass()).GetMethods()[executable._slot()];
#endif
        }

#endif // !IMPORTER && !EXPORTER

        /// <summary>
        /// Finds the <see cref="RuntimeJavaMethod"/> represented by the specified cookie.
        /// </summary>
        /// <param name="cookie"></param>
        /// <returns></returns>
        [System.Security.SecurityCritical]
        internal static RuntimeJavaMethod FromCookie(IntPtr cookie)
        {
            return (RuntimeJavaMethod)FromCookieImpl(cookie);
        }

        internal bool IsLinked
        {
            get
            {
                return parameterTypeWrappers != null;
            }
        }

        internal void Link()
        {
            Link(LoadMode.Link);
        }

        internal void Link(LoadMode mode)
        {
            lock (this)
                if (parameterTypeWrappers != null)
                    return;

            var loader = this.DeclaringType.ClassLoader;
            var ret = loader.RetTypeWrapperFromSig(Signature, mode);
            var parameters = loader.ArgJavaTypeListFromSig(Signature, mode);

            lock (this)
            {
                try
                {
                    // critical code in the finally block to avoid Thread.Abort interrupting the thread
                }
                finally
                {
                    if (parameterTypeWrappers == null)
                    {
                        Debug.Assert(returnTypeWrapper == null || returnTypeWrapper == DeclaringType.Context.PrimitiveJavaTypeFactory.VOID);

                        returnTypeWrapper = ret;
                        parameterTypeWrappers = parameters;
                        UpdateNonPublicTypeInSignatureFlag();
                        if (method == null)
                        {
                            try
                            {
                                DoLinkMethod();
                            }
                            catch
                            {
                                // HACK if linking fails, we unlink to make sure
                                // that the next link attempt will fail again
                                returnTypeWrapper = null;
                                parameterTypeWrappers = null;
                                throw;
                            }
                        }
                    }
                }
            }
        }

        protected virtual void DoLinkMethod()
        {
            method = definedMethod = DeclaringType.LinkMethod(this);
        }

        [Conditional("DEBUG")]
        internal void AssertLinked()
        {
            if (!(parameterTypeWrappers != null && returnTypeWrapper != null))
                DeclaringType.ClassLoader.Diagnostics.GenericRuntimeError($"AssertLinked failed: {DeclaringType.Name}::{Name}{Signature}");

            Debug.Assert(parameterTypeWrappers != null && returnTypeWrapper != null, DeclaringType.Name + "::" + Name + Signature);
        }

        internal RuntimeJavaType ReturnType
        {
            get
            {
                AssertLinked();
                return returnTypeWrapper;
            }
        }

        internal RuntimeJavaType[] GetParameters()
        {
            AssertLinked();
            return parameterTypeWrappers;
        }

#if !EXPORTER
        internal DefineMethodHelper GetDefineMethodHelper()
        {
            return new DefineMethodHelper(this);
        }
#endif

        internal Type ReturnTypeForDefineMethod
        {
            get
            {
                return ReturnType.TypeAsSignatureType;
            }
        }

        internal Type[] GetParametersForDefineMethod()
        {
            RuntimeJavaType[] wrappers = GetParameters();
            int len = wrappers.Length;
            if (HasCallerID)
            {
                len++;
            }
            Type[] temp = new Type[len];
            for (int i = 0; i < wrappers.Length; i++)
            {
                temp[i] = wrappers[i].TypeAsSignatureType;
            }
            if (HasCallerID)
            {
                temp[len - 1] = DeclaringType.Context.JavaBase.TypeOfIkvmInternalCallerID.TypeAsSignatureType;
            }
            return temp;
        }

        /// <summary>
        /// Gets the .NET method. For Java types this is the method that contains the compiled bytecode, and for remapped types the method itself, not its helper.
        /// For some artificial methods, notably <c>wrap()</c> in enums, it is <c>null</c>.
        /// </summary>
        /// <remarks>
        /// Code in a module has to refer to the method as it was defined. For a baked method, .NET loads the types in the signature while the instruction is
        /// written, and has the runtime finish the ones that nobody has used yet. That can be the very class whose code is being written, or one that
        /// another thread is finishing. A dynamic method can only refer to the baked method.
        /// </remarks>
        /// <param name="baked"><c>true</c> for the baked method, which <see cref="ResolveMethod"/> must have looked up before; <c>false</c> for the method as it was
        /// defined; <c>null</c> for the baked method if it has been looked up, and otherwise the method as it was defined.</param>
        /// <returns>The method.</returns>
        /// <exception cref="InternalException">The baked method is wanted, but hasn't been looked up.</exception>
        internal MethodBase GetMethod(bool? baked = null)
        {
            AssertLinked();

            if (baked == false)
                return definedMethod;

            if (baked == true && method is MethodBuilder)
                throw new InternalException($"The baked method of {DeclaringType.Name}.{Name}{Signature} has not been looked up.");

            return method;
        }

        internal string RealName
        {
            get
            {
                AssertLinked();
                return method.Name;
            }
        }

        internal bool IsAbstract
        {
            get
            {
                return (Modifiers & Modifiers.Abstract) != 0;
            }
        }

        internal bool RequiresNonVirtualDispatcher
        {
            get
            {
                return !IsConstructor
                    && !IsStatic
                    && !IsPrivate
                    && !IsAbstract
                    && !IsFinal
                    && !DeclaringType.IsFinal;
            }
        }

#if !IMPORTER && !EXPORTER

        internal Type GetDelegateType()
        {
            var paramTypes = GetParameters();
            if (paramTypes.Length > MethodHandleUtil.MaxArity)
            {
                var type = DeclaringType.TypeAsBaseType.Assembly.GetType(ReturnType == DeclaringType.Context.PrimitiveJavaTypeFactory.VOID ? "__<>NVIV`" + paramTypes.Length : "__<>NVI`" + (paramTypes.Length + 1));
                if (type == null)
                    type = DeclaringType.ClassLoader.GetTypeWrapperFactory().DefineDelegate(paramTypes.Length, ReturnType == DeclaringType.Context.PrimitiveJavaTypeFactory.VOID);

                var types = new Type[paramTypes.Length + (ReturnType == DeclaringType.Context.PrimitiveJavaTypeFactory.VOID ? 0 : 1)];
                for (int i = 0; i < paramTypes.Length; i++)
                    types[i] = paramTypes[i].TypeAsSignatureType;

                if (ReturnType != DeclaringType.Context.PrimitiveJavaTypeFactory.VOID)
                    types[types.Length - 1] = ReturnType.TypeAsSignatureType;

                return type.MakeGenericType(types);
            }

            return DeclaringType.Context.MethodHandleUtil.CreateMemberWrapperDelegateType(paramTypes, ReturnType);
        }

        /// <summary>
        /// Resolves the potentially dynamic member into it's final runtime method.
        /// </summary>
        internal virtual void ResolveMethod()
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            // if we've still got the builder object, we need to replace it with the real thing before we can call it
            if (method is MethodBuilder mb)
                method = ResolveMethodBuilder(mb);
#endif
        }

#if !FIRST_PASS

        /// <summary>
        /// Gets the final runtime method that the builder has defined. The declaring type must have been finished.
        /// </summary>
        /// <param name="mb"></param>
        /// <returns></returns>
        protected static MethodBase ResolveMethodBuilder(MethodBuilder mb)
        {
#if NETFRAMEWORK
            var token = mb.GetToken().Token;
#else
            // the declaring type has been baked by the time we get here, so the builder holds the final MethodDef
            // token of the emitted method, and ModuleBuilder forwards ResolveMethod to the underlying runtime module
            var token = mb.MetadataToken;
#endif
            return mb.Module.ResolveMethod(token) ?? throw new InternalException("Could not resolve method against runtime type.");
        }

#endif

        [HideFromJava]
        internal virtual object InvokeNonvirtualRemapped(object obj, object[] args)
        {
            throw new InvalidOperationException();
        }

        /// <summary>
        /// Dynamically invokes the method and potentially unwraps any exceptions.
        /// </summary>
        /// <param name="mb"></param>
        /// <param name="obj"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        [HideFromJava]
        protected static object InvokeAndUnwrapException(MethodBase mb, object obj, object[] args)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            try
            {
                return mb.Invoke(obj, args);
            }
            catch (TargetInvocationException e)
            {
                throw ikvm.runtime.Util.mapException(e.InnerException);
            }
#endif
        }

        /// <summary>
        /// Dynamically invokes the method and potentially unwraps any exceptions.
        /// </summary>
        /// <param name="obj"></param>
        /// <param name="args"></param>
        /// <returns></returns>
        [HideFromJava]
        internal virtual object Invoke(object obj, object[] args)
        {
            return InvokeAndUnwrapException(method, obj, args);
        }

        [HideFromJava]
        internal virtual object CreateInstance(object[] args)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            try
            {
                return ((ConstructorInfo)method).Invoke(args);
            }
            catch (TargetInvocationException x)
            {
                throw ikvm.runtime.Util.mapException(x.InnerException);
            }
#endif
        }

        /// <summary>
        /// Creates an instance of a delegate type that is written in Java.
        /// </summary>
        /// <param name="target">The object that implements the nested interface of the delegate type.</param>
        /// <param name="invoke">The method of that interface.</param>
        /// <returns></returns>
        [HideFromJava]
        protected object CreateDelegate(object target, MethodInfo invoke)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            // .NET would create a delegate without a target, and calling that one ends the process
            if (target == null)
                throw new java.lang.NullPointerException();

            return Delegate.CreateDelegate(DeclaringType.TypeAsBaseType, target, invoke);
#endif
        }

#endif // !IMPORTER && !EXPORTER

        internal static OpCode SimpleOpCodeToOpCode(SimpleOpCode opc) => opc switch
        {
            SimpleOpCode.Call => OpCodes.Call,
            SimpleOpCode.Callvirt => OpCodes.Callvirt,
            SimpleOpCode.Newobj => OpCodes.Newobj,
            _ => throw new InvalidOperationException(),
        };

        internal virtual bool IsOptionalAttributeAnnotationValue => false;

        internal bool IsConstructor => Name == (object)StringConstants.INIT;

        internal bool IsClassInitializer => Name == (object)StringConstants.CLINIT;

        internal bool IsVirtual => (modifiers & (Modifiers.Static | Modifiers.Private)) == 0 && !IsConstructor;

        internal bool IsFinalizeOrClone
        {
            get
            {
                return IsProtected && (DeclaringType == DeclaringType.Context.JavaBase.TypeOfJavaLangObject || DeclaringType == DeclaringType.Context.JavaBase.TypeOfjavaLangThrowable) && (Name == StringConstants.CLONE || Name == StringConstants.FINALIZE);
            }
        }

    }

}
