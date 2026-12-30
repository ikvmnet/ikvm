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
using System.Threading;

using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Linking;
using IKVM.Attributes;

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

    abstract class RuntimeJavaField : RuntimeJavaMember
    {

#if !IMPORTER && !FIRST_PASS && !EXPORTER
        volatile java.lang.reflect.Field reflectionField;
#endif
        FieldInfo field;
        RuntimeJavaType fieldType;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="declaringType"></param>
        /// <param name="fieldType"></param>
        /// <param name="name"></param>
        /// <param name="sig"></param>
        /// <param name="modifiers"></param>
        /// <param name="field"></param>
        /// <param name="flags"></param>
        internal RuntimeJavaField(RuntimeJavaType declaringType, RuntimeJavaType fieldType, string name, string sig, Modifiers modifiers, FieldInfo field, MemberFlags flags) :
            base(declaringType, name, sig, modifiers, flags)
        {
            if (name == null)
                throw new ArgumentNullException();
            if (sig == null)
                throw new ArgumentNullException();

            this.fieldType = fieldType;
            this.field = field;

            UpdateNonPublicTypeInSignatureFlag();

#if IMPORTER
            if (IsFinal && 
                DeclaringType.IsPublic && 
                !DeclaringType.IsInterface && 
                (IsPublic || (IsProtected && !DeclaringType.IsFinal)) &&
                !DeclaringType.ClassLoader.StrictFinalFieldSemantics && 
                DeclaringType.IsDynamic && 
                this is not RuntimeConstantJavaField && 
                this is not RuntimeByteCodePropertyJavaField)
            {
                SetType2FinalField();
            }
#endif
        }

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="declaringType"></param>
        /// <param name="fieldType"></param>
        /// <param name="name"></param>
        /// <param name="sig"></param>
        /// <param name="modifiers"></param>
        /// <param name="field"></param>
        internal RuntimeJavaField(RuntimeJavaType declaringType, RuntimeJavaType fieldType, string name, string sig, ExModifiers modifiers, FieldInfo field) :
            this(declaringType, fieldType, name, sig, modifiers.Modifiers, field, (modifiers.IsInternal ? MemberFlags.InternalAccess : MemberFlags.None))
        {

        }

        void UpdateNonPublicTypeInSignatureFlag()
        {
            if ((IsPublic || IsProtected) && fieldType != null && !IsAccessStub)
            {
                if (!fieldType.IsPublic && !fieldType.IsUnloadable)
                {
                    SetNonPublicTypeInSignatureFlag();
                }
            }
        }

        /// <summary>
        /// Gets the CLR <see cref="FieldInfo"/> that forms the implementation of the field.
        /// </summary>
        /// <returns></returns>
        internal FieldInfo GetField()
        {
            AssertLinked();
            return field;
        }

        /// <summary>
        /// Fails if the field has not yet been linked.
        /// </summary>
        [Conditional("DEBUG")]
        internal void AssertLinked()
        {
            if (fieldType == null)
                throw new InternalException($"Field is not linked: {DeclaringType.Name}::{Name} ({Signature})");

            Debug.Assert(fieldType != null, this.DeclaringType.Name + "::" + this.Name + " (" + this.Signature + ")");
        }

#if !IMPORTER && !EXPORTER

        /// <summary>
        /// Gets the <see cref="RuntimeJavaField"/> for the given <see cref="java.lang.reflect.Field"/>.
        /// </summary>
        /// <param name="field"></param>
        /// <returns></returns>
        internal static RuntimeJavaField FromField(java.lang.reflect.Field field)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            int slot = field._slot();
            if (slot == -1)
            {
                // it's a Field created by Unsafe.objectFieldOffset(Class,String) so we must resolve based on the name
                foreach (var fw in RuntimeJavaType.FromClass(field.getDeclaringClass()).GetFields())
                    if (fw.Name == field.getName())
                        return fw;
            }

            return RuntimeJavaType.FromClass(field.getDeclaringClass()).GetFields()[slot];
#endif
        }

        internal object ToField(bool copy)
        {
            return ToField(copy, null);
        }

        internal object ToField(bool copy, int? fieldIndex)
        {
#if FIRST_PASS
            throw new NotImplementedException();
#else
            java.lang.reflect.Field field = reflectionField;
            if (field == null)
            {
                const Modifiers ReflectionFieldModifiersMask = Modifiers.Public | Modifiers.Private | Modifiers.Protected | Modifiers.Static | Modifiers.Final | Modifiers.Volatile | Modifiers.Transient | Modifiers.Synthetic | Modifiers.Enum;
                Link();
                field = new java.lang.reflect.Field(
                    DeclaringType.ClassObject,
                    Name,
                    FieldTypeWrapper.EnsureLoadable(DeclaringType.ClassLoader).ClassObject,
                    (int)(Modifiers & ReflectionFieldModifiersMask) | (IsInternal ? 0x40000000 : 0),
                    fieldIndex ?? Array.IndexOf(DeclaringType.GetFields(), this),
                    DeclaringType.GetGenericFieldSignature(this),
                    null
                );
            }

            lock (this)
            {
                if (reflectionField == null)
                    reflectionField = field;
                else
                    field = reflectionField;
            }

            if (copy)
                field = field.copy();

            return field;
#endif
        }

#endif

        /// <summary>
        /// Resolves the <see cref="RuntimeJavaField"/> instance referenced by the specified cookie.
        /// </summary>
        /// <param name="cookie"></param>
        /// <returns></returns>
        [System.Security.SecurityCritical]
        internal static RuntimeJavaField FromCookie(IntPtr cookie)
        {
            return (RuntimeJavaField)FromCookieImpl(cookie);
        }

        internal RuntimeJavaType FieldTypeWrapper
        {
            get
            {
                AssertLinked();
                return fieldType;
            }
        }

#if EMITTERS

        /// <summary>
        /// Gets whether the field holds a value type, although it is an object for Java. That is so for ghost interfaces, such as CharSequence, and for the
        /// value types of .NET.
        /// </summary>
        protected bool HoldsValueType => FieldTypeWrapper.IsUnloadable == false && (FieldTypeWrapper.IsGhost || FieldTypeWrapper.IsNonPrimitiveValueType);

        /// <summary>
        /// Emits the IL code to set the value of the field.
        /// </summary>
        /// <param name="il"></param>
        internal void EmitGet(CodeEmitter il)
        {
            AssertLinked();
            EmitGetImpl(il);
        }

        /// <summary>
        /// Emits the IL code to set the value of the field.
        /// </summary>
        /// <param name="il"></param>
        protected abstract void EmitGetImpl(CodeEmitter il);

        /// <summary>
        /// Emits the IL code to implement the unsafe get operation.
        /// </summary>
        /// <param name="il"></param>
        internal void EmitUnsafeGet(CodeEmitter il)
        {
            AssertLinked();
            EmitUnsafeGetImpl(il);
        }

        /// <summary>
        /// Emits the IL code to implement the unsafe get operation.
        /// </summary>
        /// <param name="il"></param>
        protected virtual void EmitUnsafeGetImpl(CodeEmitter il)
        {
            EmitGetImpl(il);
        }

        /// <summary>
        /// Emits the IL code to implement the unsafe volatile get operation. If the field isn't primitive, the result is an object.
        /// </summary>
        /// <param name="il"></param>
        internal void EmitUnsafeVolatileGet(CodeEmitter il)
        {
            AssertLinked();
            EmitUnsafeVolatileGetImpl(il);
        }

        /// <summary>
        /// Emits the IL code to implement the unsafe volatile get operation. If the field isn't primitive, the result is an object.
        /// </summary>
        /// <remarks>
        /// A constant never changes. If a method loads the field, it does so in the way the field was declared.
        /// </remarks>
        /// <param name="il"></param>
        protected virtual void EmitUnsafeVolatileGetImpl(CodeEmitter il)
        {
            EmitGetImpl(il);

            if (HoldsValueType)
                FieldTypeWrapper.EmitConvSignatureTypeToStackType(il);
        }

        /// <summary>
        /// Emits the IL code to implement the set operation.
        /// </summary>
        /// <param name="il"></param>
        internal void EmitSet(CodeEmitter il)
        {
            AssertLinked();
            EmitSetImpl(il);
        }

        /// <summary>
        /// Emits the IL code to implement the set operation.
        /// </summary>
        /// <param name="il"></param>
        protected abstract void EmitSetImpl(CodeEmitter il);

        /// <summary>
        /// Gets how code loads and stores the field.
        /// </summary>
        internal virtual FieldAccessKind AccessKind => FieldAccessKind.Method;

        /// <summary>
        /// Emits the IL code to implement the set operation, without the memory barrier after the one of a volatile field.
        /// </summary>
        /// <param name="il"></param>
        internal void EmitSetWithoutBarrier(CodeEmitter il)
        {
            AssertLinked();
            EmitSetWithoutBarrierImpl(il);
        }

        /// <summary>
        /// Emits the IL code to implement the set operation, without the memory barrier after the one of a volatile field.
        /// </summary>
        /// <param name="il"></param>
        protected virtual void EmitSetWithoutBarrierImpl(CodeEmitter il) => EmitSetImpl(il);

        /// <summary>
        /// Emits the IL code to implement the unsafe set operation.
        /// </summary>
        /// <param name="il"></param>
        internal void EmitUnsafeSet(CodeEmitter il)
        {
            AssertLinked();
            EmitSetImpl(il);
        }

        /// <summary>
        /// Emits the IL code to implement the unsafe set operation.
        /// </summary>
        /// <param name="il"></param>
        protected virtual void EmitUnsafeSetImpl(CodeEmitter il)
        {
            EmitSetImpl(il);
        }

        /// <summary>
        /// Emits the IL code to implement the unsafe volatile set operation. The caller adds the memory barrier after it, if there has to be one.
        /// </summary>
        /// <param name="il"></param>
        internal void EmitUnsafeVolatileSet(CodeEmitter il)
        {
            AssertLinked();
            EmitUnsafeVolatileSetImpl(il);
        }

        /// <summary>
        /// Emits the IL code to implement the unsafe volatile set operation. The caller adds the memory barrier after it, if there has to be one.
        /// </summary>
        /// <remarks>
        /// If a method stores in the field, it does so in the way the field was declared.
        /// </remarks>
        /// <param name="il"></param>
        protected virtual void EmitUnsafeVolatileSetImpl(CodeEmitter il)
        {
            if (HoldsValueType)
                FieldTypeWrapper.EmitConvStackTypeToSignatureType(il, null);

            EmitSetImpl(il);
        }

        /// <summary>
        /// Emits the IL code to implement an unsafe compare/exchange operation. The stack is expected to contain the object,
        /// the comparand and the value. The applied value is placed on the stack after execution.
        /// </summary>
        /// <param name="il"></param>
        internal void EmitUnsafeCompareAndSwap(CodeEmitter il)
        {
            AssertLinked();
            EmitUnsafeCompareAndSwapImpl(il);
        }

        /// <summary>
        /// Emits the IL code to implement an unsafe compare/exchange operation. The stack is expected to contain the object,
        /// the comparand and the value. The applied value is placed on the stack after execution.
        /// </summary>
        /// <param name="il"></param>
        protected virtual void EmitUnsafeCompareAndSwapImpl(CodeEmitter il)
        {
            throw new NotSupportedException();
        }

#endif

#if IMPORTER

        internal bool IsLinked
        {
            get { return fieldType != null; }
        }

#endif

        internal void Link()
        {
            Link(LoadMode.Link);
        }

        internal void Link(LoadMode mode)
        {
            lock (this)
                if (fieldType != null)
                    return;

            var fld = DeclaringType.ClassLoader.FieldTypeWrapperFromSig(Signature, mode);

            lock (this)
            {
                try
                {
                    // critical code in the finally block to avoid Thread.Abort interrupting the thread
                }
                finally
                {
                    if (fieldType == null)
                    {
                        fieldType = fld;
                        UpdateNonPublicTypeInSignatureFlag();

                        try
                        {
                            field = this.DeclaringType.LinkField(this);
                        }
                        catch
                        {
                            // HACK if linking fails, we unlink to make sure
                            // that the next link attempt will fail again
                            fieldType = null;
                            throw;
                        }
                    }
                }
            }
        }

        internal bool IsVolatile
        {
            get
            {
                return (Modifiers & Modifiers.Volatile) != 0;
            }
        }

        internal bool IsSerialVersionUID
        {
            get
            {
                // a serialVersionUID field must be static and final to be recognized (see ObjectStreamClass.getDeclaredSUID())
                return (Modifiers & (Modifiers.Static | Modifiers.Final)) == (Modifiers.Static | Modifiers.Final)
                    && Name == "serialVersionUID"
                    && (FieldTypeWrapper == DeclaringType.Context.PrimitiveJavaTypeFactory.LONG
                        || FieldTypeWrapper == DeclaringType.Context.PrimitiveJavaTypeFactory.INT
                        || FieldTypeWrapper == DeclaringType.Context.PrimitiveJavaTypeFactory.CHAR
                        || FieldTypeWrapper == DeclaringType.Context.PrimitiveJavaTypeFactory.SHORT
                        || FieldTypeWrapper == DeclaringType.Context.PrimitiveJavaTypeFactory.BYTE);
            }
        }

        internal static RuntimeJavaField Create(RuntimeJavaType declaringType, RuntimeJavaType fieldType, FieldInfo fi, string name, string sig, ExModifiers modifiers)
        {
            // volatile long & double field accesses must be made atomic
            if ((modifiers.Modifiers & Modifiers.Volatile) != 0 && (sig == "J" || sig == "D"))
                return new RuntimeVolatileLongDoubleJavaField(declaringType, fieldType, fi, name, sig, modifiers);

            return new RuntimeSimpleJavaField(declaringType, fieldType, fi, name, sig, modifiers);
        }

#if !IMPORTER && !EXPORTER
        internal virtual void ResolveField()
        {
            var fb = field as FieldBuilder;
            if (fb != null)
            {
#if NETFRAMEWORK
                var token = fb.GetToken().Token;
#else
                // the declaring type has been baked by the time we get here, so the builder holds the final FieldDef
                // token of the emitted field, and ModuleBuilder forwards ResolveField to the underlying runtime module
                var token = fb.MetadataToken;
#endif
                field = fb.DeclaringType.Module.ResolveField(token) ?? throw new InternalException("Could not resolve field against runtime type.");
            }
        }

#if !FIRST_PASS

        /// <summary>
        /// Gets the value of the field.
        /// </summary>
        /// <param name="obj"></param>
        /// <returns></returns>
        internal abstract object GetValue(object obj);

        /// <summary>
        /// Sets the value of the field.
        /// </summary>
        /// <param name="obj"></param>
        /// <param name="value"></param>
        internal abstract void SetValue(object obj, object value);

        Delegate unsafeGetValueDelegate;
        Delegate unsafeSetValueDelegate;
        Delegate unsafeVolatileGetDelegate;
        Delegate unsafeVolatileSetDelegate;
        Delegate unsafeCompareExchangeDelegate;

        /// <summary>
        /// Performs an unsafe get operation on the field.
        /// </summary>
        /// <param name="obj"></param>
        /// <returns></returns>
        internal virtual TField UnsafeGetValue<TField>(object obj)
        {
            return ((Func<object, TField>)GetUnsafeGetDelegate())(obj);
        }

        /// <summary>
        /// Gets a delegate capable of performing an unsafe get operation on the field.
        /// </summary>
        /// <returns></returns>
        Delegate GetUnsafeGetDelegate()
        {
            if (unsafeGetValueDelegate == null)
                Interlocked.CompareExchange(ref unsafeGetValueDelegate, CreateUnsafeGetDelegate(), null);

            return unsafeGetValueDelegate;
        }

        /// <summary>
        /// Creates a delegate capable of performing an unsafe get operation on the field.
        /// </summary>
        /// <returns></returns>
        Delegate CreateUnsafeGetDelegate()
        {
            DeclaringType.Finish();
            if (FieldTypeWrapper.IsUnloadable == false)
                FieldTypeWrapper.Finish();

            ResolveField();

            var ft = FieldTypeWrapper.IsPrimitive ? FieldTypeWrapper.TypeAsSignatureType : typeof(object);
            var dm = DynamicMethodUtil.Create($"__<UnsafeGet>__{DeclaringType.Name.Replace(".", "_")}__{Name}", DeclaringType.TypeAsTBD, true, ft, new[] { typeof(object) });
            var il = JVM.Context.CodeEmitterFactory.Create(dm);

            if (IsStatic == false)
                il.Emit(OpCodes.Ldarg_0);

            EmitUnsafeGet(il);

            // the field holds a value type, but the delegate returns an object
            if (HoldsValueType)
                FieldTypeWrapper.EmitConvSignatureTypeToStackType(il);

            il.Emit(OpCodes.Ret);
            il.DoEmit();
            return dm.CreateDelegate(typeof(Func<,>).MakeGenericType(typeof(object), ft));
        }

        /// <summary>
        /// Performs an unsafe set operation on the field.
        /// </summary>
        /// <typeparam name="TField"></typeparam>
        /// <param name="obj"></param>
        /// <param name="value"></param>
        internal virtual void UnsafeSetValue<TField>(object obj, TField value)
        {
            ((Action<object, TField>)GetUnsafeSetDelegate())(obj, value);
        }

        /// <summary>
        /// Gets a delegate capable of performing an unsafe set operation on the field.
        /// </summary>
        /// <returns></returns>
        Delegate GetUnsafeSetDelegate()
        {
            if (unsafeSetValueDelegate == null)
                Interlocked.CompareExchange(ref unsafeSetValueDelegate, CreateUnsafeSetDelegate(), null);

            return unsafeSetValueDelegate;
        }

        /// <summary>
        /// Creates a delegate capable of performing an unsafe set operation on the field.
        /// </summary>
        /// <returns></returns>
        Delegate CreateUnsafeSetDelegate()
        {
            DeclaringType.Finish();
            if (FieldTypeWrapper.IsUnloadable == false)
                FieldTypeWrapper.Finish();

            ResolveField();

            var ft = FieldTypeWrapper.IsPrimitive ? FieldTypeWrapper.TypeAsSignatureType : typeof(object);
            var dm = DynamicMethodUtil.Create($"__<UnsafeSet>__{DeclaringType.Name.Replace(".", "_")}__{Name}", DeclaringType.TypeAsTBD, true, typeof(void), new[] { typeof(object), ft });
            var il = JVM.Context.CodeEmitterFactory.Create(dm);

            if (IsStatic == false)
                il.Emit(OpCodes.Ldarg_0);

            il.Emit(OpCodes.Ldarg_1);

            // the field holds a value type, but the delegate is given an object
            if (HoldsValueType)
                FieldTypeWrapper.EmitConvStackTypeToSignatureType(il, null);

            EmitUnsafeSet(il);

            il.Emit(OpCodes.Ret);
            il.DoEmit();
            return dm.CreateDelegate(typeof(Action<,>).MakeGenericType(typeof(object), ft));
        }

        /// <summary>
        /// Performs an unsafe volatile get operation on the field.
        /// </summary>
        /// <typeparam name="TField"></typeparam>
        /// <param name="obj"></param>
        /// <returns></returns>
        internal virtual TField UnsafeVolatileGet<TField>(object obj)
        {
            return ((Func<object, TField>)GetUnsafeVolatileGetDelegate())(obj);
        }

        /// <summary>
        /// Gets a delegate capable of performing an unsafe volatile get operation on the field.
        /// </summary>
        /// <returns></returns>
        Delegate GetUnsafeVolatileGetDelegate()
        {
            if (unsafeVolatileGetDelegate == null)
                Interlocked.CompareExchange(ref unsafeVolatileGetDelegate, CreateUnsafeVolatileGetDelegate(), null);

            return unsafeVolatileGetDelegate;
        }

        /// <summary>
        /// Creates a delegate capable of performing an unsafe volatile get operation on the field.
        /// </summary>
        /// <returns></returns>
        Delegate CreateUnsafeVolatileGetDelegate()
        {
            // a load has no local variable of the field's type, as a store has. So that type needn't be finished: .NET asks for it if it needs it
            DeclaringType.Finish();

            ResolveField();
            var ft = FieldTypeWrapper.IsPrimitive ? FieldTypeWrapper.TypeAsSignatureType : typeof(object);
            var dm = new DynamicMethod($"__<UnsafeVolatileGet>__{DeclaringType.Name.Replace(".", "_")}__{Name}", ft, new[] { typeof(object) }, DeclaringType.TypeAsTBD.Module, true);
            var il = JVM.Context.CodeEmitterFactory.Create(dm);

            if (IsStatic == false)
                il.Emit(OpCodes.Ldarg_0);

            EmitUnsafeVolatileGet(il);

            il.Emit(OpCodes.Ret);
            il.DoEmit();
            return dm.CreateDelegate(typeof(Func<,>).MakeGenericType(typeof(object), ft));
        }

        /// <summary>
        /// Performs an unsafe volatile set operation on the field.
        /// </summary>
        /// <typeparam name="TField"></typeparam>
        /// <param name="obj"></param>
        /// <param name="value"></param>
        /// <returns></returns>
        internal virtual void UnsafeVolatileSet<TField>(object obj, TField value)
        {
            ((Action<object, TField>)GetUnsafeVolatileSetDelegate())(obj, value);
        }

        /// <summary>
        /// Gets a delegate capable of performing an unsafe volatile set operation on the field.
        /// </summary>
        /// <returns></returns>
        Delegate GetUnsafeVolatileSetDelegate()
        {
            if (unsafeVolatileSetDelegate == null)
                Interlocked.CompareExchange(ref unsafeVolatileSetDelegate, CreateUnsafeVolatileSetDelegate(), null);

            return unsafeVolatileSetDelegate;
        }

        /// <summary>
        /// Creates a delegate capable of performing an unsafe volatile set operation on the field.
        /// </summary>
        /// <returns></returns>
        Delegate CreateUnsafeVolatileSetDelegate()
        {
            DeclaringType.Finish();
            if (FieldTypeWrapper.IsUnloadable == false)
                FieldTypeWrapper.Finish();

            ResolveField();
            var ft = FieldTypeWrapper.IsPrimitive ? FieldTypeWrapper.TypeAsSignatureType : typeof(object);
            var dm = DynamicMethodUtil.Create($"__<UnsafeVolatileSet>__{DeclaringType.Name.Replace(".", "_")}__{Name}", DeclaringType.TypeAsTBD, true, typeof(void), new[] { typeof(object), ft });
            var il = JVM.Context.CodeEmitterFactory.Create(dm);

            if (IsStatic == false)
                il.Emit(OpCodes.Ldarg_0);

            il.Emit(OpCodes.Ldarg_1);
            EmitUnsafeVolatileSet(il);

            il.Emit(OpCodes.Ret);
            il.DoEmit();
            return dm.CreateDelegate(typeof(Action<,>).MakeGenericType(typeof(object), ft));
        }

        /// <summary>
        /// Unsafe compare and swap implementation for the field.
        /// </summary>
        /// <typeparam name="TField"></typeparam>
        /// <param name="obj"></param>
        /// <param name="expected"></param>
        /// <param name="value"></param>
        /// <returns></returns>
        internal virtual bool UnsafeCompareAndSwap<TField>(object obj, TField expected, TField value)
        {
            return ((Func<object, TField, TField, bool>)GetUnsafeCompareAndSwapDelegate())(obj, expected, value);
        }


        /// <summary>
        /// Gets a delegate implementing the unsafe compare and swap operation on the field.
        /// </summary>
        /// <returns></returns>
        Delegate GetUnsafeCompareAndSwapDelegate()
        {
            if (unsafeCompareExchangeDelegate == null)
                Interlocked.CompareExchange(ref unsafeCompareExchangeDelegate, CreateUnsafeCompareAndSwapDelegate(), null);

            return unsafeCompareExchangeDelegate;
        }

        /// <summary>
        /// Creates a delegate implementing the unsafe compare and swap operation on the field.
        /// </summary>
        /// <returns></returns>
        Delegate CreateUnsafeCompareAndSwapDelegate()
        {
            DeclaringType.Finish();
            if (FieldTypeWrapper.IsUnloadable == false)
                FieldTypeWrapper.Finish();

            ResolveField();
            var ft = FieldTypeWrapper.IsPrimitive ? FieldTypeWrapper.TypeAsSignatureType : typeof(object);
            var dm = DynamicMethodUtil.Create($"__<UnsafeCompareAndSwap>__{DeclaringType.Name.Replace(".", "_")}__{Name}", DeclaringType.TypeAsTBD, true, typeof(bool), new[] { typeof(object), ft, ft });
            var il = JVM.Context.CodeEmitterFactory.Create(dm);

            if (IsStatic == false)
                il.Emit(OpCodes.Ldarg_0);

            il.Emit(OpCodes.Ldarg_1);
            il.Emit(OpCodes.Ldarg_2);
            EmitUnsafeCompareAndSwap(il);

            il.Emit(OpCodes.Ret);
            il.DoEmit();
            return dm.CreateDelegate(typeof(Func<,,,>).MakeGenericType(typeof(object), ft, ft, typeof(bool)));
        }

#endif

#endif

    }

}
