/*
  Copyright (C) 2008-2013 Jeroen Frijters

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

using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Runtime;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime.Compiler2;

/// <summary>
/// Replaces calls of sun.misc.Unsafe by instructions that work with the array component or the field directly.
/// </summary>
/// <remarks>
/// This is possible if the type of the array is known, or if it is known to which field the offset belongs. The first argument of all these
/// methods is the Unsafe itself.
/// </remarks>
static class UnsafeIntrinsics
{

    /// <summary>
    /// The index of the argument with the object or the array.
    /// </summary>
    const int TargetArgument = 1;

    /// <summary>
    /// The index of the argument with the offset of the field or the component.
    /// </summary>
    const int OffsetArgument = 2;

    /// <summary>
    /// The index of the argument that is stored, or that is expected to be there.
    /// </summary>
    const int ValueArgument = 3;

    /// <summary>
    /// The index of the argument that is stored if the expected value was there.
    /// </summary>
    const int UpdateArgument = 4;

    /// <summary>
    /// Writes the code that replaces a call. The arguments are on the stack.
    /// </summary>
    /// <param name="context"></param>
    /// <returns>Whether there is any for these arguments.</returns>
    internal static bool Emit(IntrinsicContext context) => context.Method.Name switch
    {
        "getObject" or "getObjectVolatile" => EmitGetObject(context),
        "putObject" or "putOrderedObject" => EmitPutObject(context, isVolatile: false),
        "putObjectVolatile" => EmitPutObject(context, isVolatile: true),
        "compareAndSwapObject" => EmitCompareAndSwapObject(context),
        "compareAndSwapInt" => EmitCompareAndSwap(context, context.Context.Context.PrimitiveJavaTypeFactory.INT),
        "compareAndSwapLong" => EmitCompareAndSwap(context, context.Context.Context.PrimitiveJavaTypeFactory.LONG),
        "getAndSetObject" => EmitGetAndSetObject(context),
        "getAndSetInt" => EmitGetAndSetField(context, context.Context.Context.InterlockedMethods.ExchangeInt32),
        "getAndSetLong" => EmitGetAndSetField(context, context.Context.Context.InterlockedMethods.ExchangeInt64),
        "getAndAddInt" => EmitGetAndAddField(context, context.Context.Context.InterlockedMethods.AddInt32),
        "getAndAddLong" => EmitGetAndAddField(context, context.Context.Context.InterlockedMethods.AddInt64),
        _ => false,
    };

    /// <summary>
    /// Writes the instructions that drop the Unsafe. It must not be null.
    /// </summary>
    /// <param name="context"></param>
    static void EmitPopUnsafe(IntrinsicContext context)
    {
#if IMPORTER
        // the class library itself can be trusted
        if (IsClassLibrary(context.Caller.DeclaringType))
        {
            context.Emitter.Emit(OpCodes.Pop);
            return;
        }

#endif
        context.Emitter.EmitNullCheck();
    }

    /// <summary>
    /// Gets whether a class belongs to the class library.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    static bool IsClassLibrary(RuntimeJavaType type) => type.ClassLoader == type.Context.JavaBase.TypeOfJavaLangObject.ClassLoader;

    #region Arrays

    /// <summary>
    /// Gets whether the components of an array can be accessed directly: they are objects, for .NET, too.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    static bool IsSupportedArray(RuntimeJavaType type) => !type.IsUnloadable && type.IsArray && !type.IsGhostArray && !type.ElementTypeWrapper.IsPrimitive && !type.ElementTypeWrapper.IsNonPrimitiveValueType;

    /// <summary>
    /// Gets whether an array that the analyzer knows as a type is certain to be of exactly that type. An Object[] can be a String[], and then
    /// ldelema throws an exception.
    /// </summary>
    /// <param name="arrayType"></param>
    /// <returns></returns>
    static bool IsExactArray(RuntimeJavaType arrayType)
    {
        var elementType = arrayType.GetUltimateElementTypeWrapper();
        return elementType.IsPrimitive || elementType.IsNonPrimitiveValueType || elementType.IsFinal && !elementType.IsInterface && !elementType.IsUnloadable;
    }

    /// <summary>
    /// Gets the type of the object that a call of getObject or getObjectVolatile returns, if it is replaced by the load of an array component.
    /// </summary>
    /// <param name="method">Any method, not only one of the Unsafe.</param>
    /// <param name="arguments"></param>
    /// <returns>Null if nothing more is known than that it is an object.</returns>
    internal static RuntimeJavaType GetResultType(RuntimeJavaMethod method, IntrinsicArgument<RuntimeJvmType>[] arguments)
    {
        if (method.DeclaringType.Name != "sun.misc.Unsafe" || method.Name is not ("getObject" or "getObjectVolatile"))
            return null;

        return arguments[TargetArgument].Type is { IsObject: true, Type.JavaType: var type } && IsSupportedArray(type) ? type.ElementTypeWrapper : null;
    }

    /// <summary>
    /// Writes the load of the index of a component.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="offset">The local variable with the offset of the component. It is the index multiplied by the size of a reference.</param>
    static void EmitArrayIndex(IntrinsicContext context, CodeEmitterLocal offset)
    {
        context.Emitter.Emit(OpCodes.Ldloc, offset);
        context.Emitter.Emit(OpCodes.Conv_Ovf_I4);
        context.Emitter.Emit(OpCodes.Sizeof, context.Context.Context.Types.IntPtr);
        context.Emitter.Emit(OpCodes.Div);
    }

    /// <summary>
    /// Replaces getObject and getObjectVolatile, if the target is an array.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitGetObject(IntrinsicContext context)
    {
        var arrayType = context.GetArgumentType(TargetArgument);
        if (!IsSupportedArray(arrayType))
            return false;

        var il = context.Emitter;
        var offset = il.AllocTempLocal(arrayType.Context.Types.Int64);
        var array = il.AllocTempLocal(arrayType.TypeAsLocalOrStackType);
        il.Emit(OpCodes.Stloc, offset);
        il.Emit(OpCodes.Stloc, array);
        EmitPopUnsafe(context);

        // with the prefix readonly the array may also be of a more special type
        il.Emit(OpCodes.Ldloc, array);
        EmitArrayIndex(context, offset);
        il.Emit(OpCodes.Readonly);
        il.Emit(OpCodes.Ldelema, arrayType.TypeAsLocalOrStackType.GetElementType());
        il.Emit(OpCodes.Volatile);
        il.Emit(OpCodes.Ldind_Ref);
        ReleaseTempLocals(il, offset, array);
        return true;
    }

    /// <summary>
    /// Writes an atomic operation with a component of an array.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="arrayType"></param>
    /// <param name="isCompareAndSwap">Whether it is a compare and swap, with two values after the offset. Otherwise it is an exchange with one.</param>
    static void EmitComponentOperation(IntrinsicContext context, RuntimeJavaType arrayType, bool isCompareAndSwap)
    {
        var il = context.Emitter;
        var componentType = arrayType.TypeAsLocalOrStackType.GetElementType();
        var values = new CodeEmitterLocal[isCompareAndSwap ? 2 : 1];
        for (var i = 0; i < values.Length; i++)
            values[i] = il.AllocTempLocal(componentType);

        var offset = il.AllocTempLocal(arrayType.Context.Types.Int64);
        var array = il.AllocTempLocal(arrayType.TypeAsLocalOrStackType);
        for (var i = values.Length - 1; i >= 0; i--)
            il.Emit(OpCodes.Stloc, values[i]);

        il.Emit(OpCodes.Stloc, offset);
        il.Emit(OpCodes.Stloc, array);

        if (IsExactArray(arrayType))
        {
            emitDirectOperation();
            ReleaseTempLocals(il, [.. values, offset, array]);
            return;
        }

        // if the array is of a more special type, the method has to be called
        var @unsafe = il.AllocTempLocal(context.Method.DeclaringType.TypeAsLocalOrStackType);
        var isOther = il.DefineLabel();
        var end = il.DefineLabel();
        il.Emit(OpCodes.Stloc, @unsafe);
        il.Emit(OpCodes.Ldloc, array);
        il.Emit(OpCodes.Callvirt, arrayType.Context.CompilerFactory.GetTypeMethod);
        il.Emit(OpCodes.Ldtoken, arrayType.TypeAsLocalOrStackType);
        il.Emit(OpCodes.Call, arrayType.Context.CompilerFactory.GetTypeFromHandleMethod);
        il.EmitBne_Un(isOther);
        il.Emit(OpCodes.Ldloc, @unsafe);
        emitDirectOperation();
        il.EmitBr(end);

        il.MarkLabel(isOther);
        il.Emit(OpCodes.Ldloc, @unsafe);
        il.Emit(OpCodes.Ldloc, array);
        il.Emit(OpCodes.Ldloc, offset);
        foreach (var value in values)
            il.Emit(OpCodes.Ldloc, value);

        context.Method.EmitCallvirt(il);
        il.MarkLabel(end);
        ReleaseTempLocals(il, [.. values, offset, array, @unsafe]);

        void emitDirectOperation()
        {
            EmitPopUnsafe(context);
            il.Emit(OpCodes.Ldloc, array);
            EmitArrayIndex(context, offset);

            // the array is known to be of exactly this type, so .NET needn't check it again
            il.Emit(OpCodes.Readonly);
            il.Emit(OpCodes.Ldelema, componentType);
            if (isCompareAndSwap)
            {
                EmitCompareExchange(context, componentType, values[0], values[1]);
                return;
            }

            il.Emit(OpCodes.Ldloc, values[0]);
            il.Emit(OpCodes.Call, arrayType.Context.InterlockedMethods.ExchangeOfT.MakeGenericMethod(componentType));
        }
    }

    #endregion

    #region Arrays and fields

    /// <summary>
    /// Replaces getAndSetObject.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitGetAndSetObject(IntrinsicContext context)
    {
        var targetType = context.GetArgumentType(TargetArgument);
        var valueType = context.GetArgumentType(ValueArgument);
        if (IsSupportedArray(targetType) && valueType.IsAssignableTo(targetType.ElementTypeWrapper))
        {
            EmitComponentOperation(context, targetType, isCompareAndSwap: false);
            return true;
        }

        if (FindField(context) is not { } field || !valueType.IsAssignableTo(field.FieldTypeWrapper))
            return false;

        return EmitGetAndSetField(context, context.Context.Context.InterlockedMethods.ExchangeOfT.MakeGenericMethod(field.FieldTypeWrapper.TypeAsLocalOrStackType));
    }

    /// <summary>
    /// Replaces putObject and its relatives.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="isVolatile"></param>
    /// <returns></returns>
    static bool EmitPutObject(IntrinsicContext context, bool isVolatile)
    {
        var targetType = context.GetArgumentType(TargetArgument);
        var valueType = context.GetArgumentType(ValueArgument);
        if (IsSupportedArray(targetType) && valueType.IsAssignableTo(targetType.ElementTypeWrapper))
            EmitPutComponent(context, targetType);
        else if (FindField(context) is { } field && (!field.IsFinal || context.Caller.Name == StringConstants.INIT) && valueType.IsAssignableTo(field.FieldTypeWrapper))
            EmitPutField(context, field);
        else
            return false;

        if (isVolatile)
            context.Emitter.EmitMemoryBarrier();

        return true;
    }

    /// <summary>
    /// Writes the store of a component of an array.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="arrayType"></param>
    static void EmitPutComponent(IntrinsicContext context, RuntimeJavaType arrayType)
    {
        var il = context.Emitter;
        var value = il.AllocTempLocal(arrayType.ElementTypeWrapper.TypeAsLocalOrStackType);
        var offset = il.AllocTempLocal(arrayType.Context.Types.Int64);
        var array = il.AllocTempLocal(arrayType.TypeAsLocalOrStackType);
        il.Emit(OpCodes.Stloc, value);
        il.Emit(OpCodes.Stloc, offset);
        il.Emit(OpCodes.Stloc, array);
        EmitPopUnsafe(context);

        il.Emit(OpCodes.Ldloc, array);
        EmitArrayIndex(context, offset);
        il.Emit(OpCodes.Ldloc, value);
        il.Emit(OpCodes.Stelem_Ref);
        ReleaseTempLocals(il, value, offset, array);
    }

    /// <summary>
    /// Writes the store in a field.
    /// </summary>
    /// <remarks>
    /// In the memory model of the CLR all stores are ordered, so putOrderedObject needs nothing more. It is mostly used for volatile fields, and
    /// the type model would write a memory barrier for these.
    /// </remarks>
    /// <param name="context"></param>
    /// <param name="field"></param>
    static void EmitPutField(IntrinsicContext context, RuntimeJavaField field)
    {
        var il = context.Emitter;
        var value = il.AllocTempLocal(field.FieldTypeWrapper.TypeAsLocalOrStackType);
        il.Emit(OpCodes.Stloc, value);
        var target = EmitStoreFieldTarget(context);
        il.Emit(OpCodes.Ldloc, target);
        il.Emit(OpCodes.Ldloc, value);
        il.Emit(OpCodes.Stfld, field.GetField());
        ReleaseTempLocals(il, value, target);
    }

    /// <summary>
    /// Replaces compareAndSwapObject.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitCompareAndSwapObject(IntrinsicContext context)
    {
        var targetType = context.GetArgumentType(TargetArgument);
        var expectedType = context.GetArgumentType(ValueArgument);
        var updateType = context.GetArgumentType(UpdateArgument);
        if (IsSupportedArray(targetType) && expectedType.IsAssignableTo(targetType.ElementTypeWrapper) && updateType.IsAssignableTo(targetType.ElementTypeWrapper))
        {
            EmitComponentOperation(context, targetType, isCompareAndSwap: true);
            return true;
        }

        if (FindField(context) is not { } field)
            return false;

        // ByteCodeHelper.CompareAndSwap takes any object, Interlocked.CompareExchange only one of the type of the field
        if (!expectedType.IsAssignableTo(field.FieldTypeWrapper) || !updateType.IsAssignableTo(field.FieldTypeWrapper))
        {
            EmitCompareAndSwapField(context, field);
            return true;
        }

        var il = context.Emitter;
        var fieldType = field.FieldTypeWrapper.TypeAsLocalOrStackType;
        var update = il.AllocTempLocal(fieldType);
        var expected = il.AllocTempLocal(fieldType);
        il.Emit(OpCodes.Stloc, update);
        il.Emit(OpCodes.Stloc, expected);
        var target = EmitStoreFieldTarget(context);
        il.Emit(OpCodes.Ldloc, target);
        il.Emit(OpCodes.Ldflda, field.GetField());
        EmitCompareExchange(context, fieldType, expected, update);
        ReleaseTempLocals(il, update, expected, target);
        return true;
    }

    /// <summary>
    /// Writes the call of Interlocked.CompareExchange, whose address is on the stack, and pushes whether the value was the expected one.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="type"></param>
    /// <param name="expected"></param>
    /// <param name="update"></param>
    static void EmitCompareExchange(IntrinsicContext context, Type type, CodeEmitterLocal expected, CodeEmitterLocal update)
    {
        context.Emitter.Emit(OpCodes.Ldloc, update);
        context.Emitter.Emit(OpCodes.Ldloc, expected);
        context.Emitter.Emit(OpCodes.Call, AtomicReferenceFieldUpdaterEmitter.MakeCompareExchange(context.Context.Context, type));
        context.Emitter.Emit(OpCodes.Ldloc, expected);
        context.Emitter.Emit(OpCodes.Ceq);
    }

    #endregion

    /// <summary>
    /// Lets other code of the method use local variables again.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="locals"></param>
    static void ReleaseTempLocals(CodeEmitter il, params CodeEmitterLocal[] locals)
    {
        foreach (var local in locals)
            il.ReleaseTempLocal(local);
    }

    #region Fields

    /// <summary>
    /// Writes the instructions that drop the offset and the Unsafe, and store the object between them, which is still needed.
    /// </summary>
    /// <param name="context"></param>
    /// <returns>The local variable with the object, which the caller has to release.</returns>
    static CodeEmitterLocal EmitStoreFieldTarget(IntrinsicContext context)
    {
        var target = context.Emitter.AllocTempLocal(context.Caller.DeclaringType.TypeAsLocalOrStackType);
        context.Emitter.Emit(OpCodes.Pop);
        context.Emitter.Emit(OpCodes.Stloc, target);
        EmitPopUnsafe(context);
        return target;
    }

    /// <summary>
    /// Replaces compareAndSwapInt and compareAndSwapLong.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="type">The type that the field must have.</param>
    /// <returns></returns>
    static bool EmitCompareAndSwap(IntrinsicContext context, RuntimeJavaType type)
    {
        if (FindField(context) is not { } field || field.FieldTypeWrapper != type)
            return false;

        EmitCompareAndSwapField(context, field);
        return true;
    }

    /// <summary>
    /// Writes an atomic compare and swap of a field, with a call of ByteCodeHelper.CompareAndSwap.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="field"></param>
    static void EmitCompareAndSwapField(IntrinsicContext context, RuntimeJavaField field)
    {
        var il = context.Emitter;
        var type = field.FieldTypeWrapper.TypeAsLocalOrStackType;
        var update = il.AllocTempLocal(type);
        var expected = il.AllocTempLocal(type);
        il.Emit(OpCodes.Stloc, update);
        il.Emit(OpCodes.Stloc, expected);
        var target = EmitStoreFieldTarget(context);
        il.Emit(OpCodes.Ldloc, target);
        il.Emit(OpCodes.Ldloc, expected);
        il.Emit(OpCodes.Ldloc, update);
        field.EmitUnsafeCompareAndSwap(il);
        ReleaseTempLocals(il, update, expected, target);
    }

    /// <summary>
    /// Replaces getAndSetInt and its relatives, if the target is a field.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="exchange">The method of Interlocked that stores a value in a field and returns the one that was there before.</param>
    /// <returns></returns>
    static bool EmitGetAndSetField(IntrinsicContext context, MethodInfo exchange)
    {
        if (FindField(context) is not { } field || field.FieldTypeWrapper.TypeAsSignatureType != exchange.ReturnType)
            return false;

        var il = context.Emitter;
        var value = il.AllocTempLocal(exchange.ReturnType);
        il.Emit(OpCodes.Stloc, value);
        var target = EmitStoreFieldTarget(context);
        il.Emit(OpCodes.Ldloc, target);
        il.Emit(OpCodes.Ldflda, field.GetField());
        il.Emit(OpCodes.Ldloc, value);
        il.Emit(OpCodes.Call, exchange);
        ReleaseTempLocals(il, value, target);
        return true;
    }

    /// <summary>
    /// Replaces getAndAddInt and getAndAddLong, if the target is a field.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="add">The method of Interlocked that adds a number to a field.</param>
    /// <returns></returns>
    static bool EmitGetAndAddField(IntrinsicContext context, MethodInfo add)
    {
        if (FindField(context) is not { } field || field.FieldTypeWrapper.TypeAsSignatureType != add.ReturnType)
            return false;

        var il = context.Emitter;
        var delta = il.AllocTempLocal(add.ReturnType);
        il.Emit(OpCodes.Stloc, delta);
        var target = EmitStoreFieldTarget(context);
        il.Emit(OpCodes.Ldloc, target);
        il.Emit(OpCodes.Ldflda, field.GetField());
        il.Emit(OpCodes.Ldloc, delta);
        il.Emit(OpCodes.Call, add);

        // that returns the new value
        il.Emit(OpCodes.Ldloc, delta);
        il.Emit(OpCodes.Sub);
        ReleaseTempLocals(il, delta, target);
        return true;
    }

    /// <summary>
    /// Finds the field that the offset belongs to.
    /// </summary>
    /// <remarks>
    /// It is a field of the class that contains the call. The class has the offset in a static field, and its static initializer says to which
    /// field that belongs. Nobody checks that this field isn't changed later, so this is only done in the class library.
    /// </remarks>
    /// <param name="context"></param>
    /// <returns>Null if it isn't clear.</returns>
    static RuntimeJavaField FindField(IntrinsicContext context)
    {
        var type = context.Caller.DeclaringType;
        if (!IsClassLibrary(type) || context.GetArgumentType(TargetArgument) != type)
            return null;

        if (context.GetStaticField(OffsetArgument) is not { } offsetField || offsetField.GetField()?.DeclaringType != type)
            return null;

        // TODO should we attempt to make sure the field is definitely assigned (and only once)?
        if (UnsafeOffsets.FindFieldName(context.Context, offsetField) is not { } name)
            return null;

        // a class can have several fields with the same name and different types
        RuntimeJavaField found = null;
        foreach (var field in type.GetFields())
        {
            if (field.Name != name)
                continue;

            if (found != null)
                return null;

            found = field;
        }

        return found is { IsStatic: false } ? found : null;
    }

    #endregion

}
