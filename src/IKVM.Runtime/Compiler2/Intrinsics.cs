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

using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Diagnostics;

#if IMPORTER
using IKVM.Reflection.Emit;
using IKVM.Tools.Importer;
#else
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime.Compiler2;

/// <summary>
/// The intrinsics: methods whose calls are replaced by other code, if enough is known about their arguments.
/// </summary>
/// <remarks>
/// Whether a method is an intrinsic is a property of the method. It comes from the table of the first compiler.
/// </remarks>
static class Intrinsics
{

    /// <summary>
    /// Writes the code that replaces a call. The arguments are on the stack.
    /// </summary>
    /// <param name="context"></param>
    /// <returns>Whether there is any for these arguments.</returns>
    internal static bool Emit(IntrinsicContext context) => (context.Method.DeclaringType.Name, context.Method.Name) switch
    {
        ("java.lang.Class", "desiredAssertionStatus") => EmitDesiredAssertionStatus(context),
        ("java.lang.Float", "floatToRawIntBits") => EmitConversion(context, "IKVM.Runtime.FloatConverter", "ToInt"),
        ("java.lang.Float", "intBitsToFloat") => EmitConversion(context, "IKVM.Runtime.FloatConverter", "ToFloat"),
        ("java.lang.Double", "doubleToRawLongBits") => EmitConversion(context, "IKVM.Runtime.DoubleConverter", "ToLong"),
        ("java.lang.Double", "longBitsToDouble") => EmitConversion(context, "IKVM.Runtime.DoubleConverter", "ToDouble"),
        ("java.lang.System", "arraycopy") => EmitArrayCopy(context),
        ("java.lang.ThreadLocal", "<init>") => EmitThreadLocal(context),
        ("java.util.concurrent.atomic.AtomicReferenceFieldUpdater", "newUpdater") => EmitAtomicReferenceFieldUpdater(context),
        ("ikvm.runtime.Util", "getInstanceTypeFromClass") => EmitInstanceType(context),
        ("sun.misc.Unsafe", _) => UnsafeIntrinsics.Emit(context),
#if IMPORTER
        ("sun.reflect.Reflection", "getCallerClass") => EmitCallerClass(context),
        ("java.lang.ClassLoader", "getClassLoader") => EmitCallerClassLoader(context),
        ("ikvm.internal.CallerID", "getCallerID") => EmitCallerID(context),
        ("java.lang.Class", "getPrimitiveClass") => EmitPrimitiveClass(context),
#endif
        _ => false,
    };

    /// <summary>
    /// Replaces Class.desiredAssertionStatus by false, if the class is compiled without assertions.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitDesiredAssertionStatus(IntrinsicContext context)
    {
        if (context.GetClassConstant(0) is not { IsUnloadable: false, ClassLoader.RemoveAsserts: true })
            return false;

        context.Emitter.Emit(OpCodes.Pop);
        context.Emitter.EmitLdc_I4(0);
        return true;
    }

    /// <summary>
    /// Replaces the conversion between a floating-point number and its bits by a method of a value type, which the JIT can inline.
    /// </summary>
    /// <param name="context"></param>
    /// <param name="converterTypeName"></param>
    /// <param name="methodName"></param>
    /// <returns></returns>
    static bool EmitConversion(IntrinsicContext context, string converterTypeName, string methodName)
    {
        var converterType = context.Context.Context.Resolver.ResolveRuntimeType(converterTypeName).AsReflection();
        var converter = context.Emitter.UnsafeAllocTempLocal(converterType);
        context.Emitter.Emit(OpCodes.Ldloca, converter);
        context.Emitter.Emit(OpCodes.Call, converterType.GetMethod(methodName));
        return true;
    }

    /// <summary>
    /// Replaces System.arraycopy by a method for the type of the arrays, if both have the same one.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitArrayCopy(IntrinsicContext context)
    {
        // arraycopy(source, sourcePosition, destination, destinationPosition, length)
        const int SourceArgument = 0, DestinationArgument = 2;

        var arrayType = context.GetArgumentType(DestinationArgument);
        if (arrayType.IsUnloadable || !arrayType.IsArray || arrayType != context.GetArgumentType(SourceArgument))
            return false;

        // the second character of the name, after the bracket, says what the components are
        var helpers = context.Context.Context.ByteCodeHelperMethods;
        context.Emitter.Emit(OpCodes.Call, arrayType.Name[1] switch
        {
            'J' or 'D' => helpers.arraycopy_primitive_8,
            'I' or 'F' => helpers.arraycopy_primitive_4,
            'S' or 'C' => helpers.arraycopy_primitive_2,
            'B' or 'Z' => helpers.arraycopy_primitive_1,

            // If the class of the components is final, every component fits. An array type is also final, but not its components.
            // TODO once the analyzer tracks actual types (i.e. it knows that a particular reference is the result of a "new" opcode) we can use
            // the fast version if the exact destination type is known
            _ when !arrayType.ElementTypeWrapper.IsArray && arrayType.ElementTypeWrapper.IsFinal => helpers.arraycopy_fast,
            _ => helpers.arraycopy,
        });

        return true;
    }

    /// <summary>
    /// Replaces the creation of a java.lang.ThreadLocal by one that is based on a field with a ThreadStaticAttribute.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitThreadLocal(IntrinsicContext context)
    {
        // there is one field for each place in the code, so only one object may be created there
        if (!context.Caller.IsClassInitializer || !context.IsExecutedOnce)
            return false;

        context.Emitter.Emit(OpCodes.Newobj, context.Context.DefineThreadLocalType());
        return true;
    }

    /// <summary>
    /// Replaces AtomicReferenceFieldUpdater.newUpdater by the creation of an updater that is made for the field.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitAtomicReferenceFieldUpdater(IntrinsicContext context)
    {
        // newUpdater(declaringClass, fieldClass, fieldName)
        const int DeclaringClassArgument = 0, FieldClassArgument = 1, FieldNameArgument = 2;

        var declaringType = context.Caller.DeclaringType;
        if (context.GetClassConstant(DeclaringClassArgument) != declaringType)
            return false;

        if (context.GetClassConstant(FieldClassArgument) is not { IsUnloadable: false, IsPrimitive: false, IsNonPrimitiveValueType: false, IsGhost: false } fieldType)
            return false;

        if (context.GetStringConstant(FieldNameArgument) is not { } fieldName)
            return false;

        var field = declaringType.GetFieldWrapper(fieldName, fieldType.SignatureName);
        if (field == null || field.IsStatic || !field.IsVolatile || field.DeclaringType != declaringType || field.FieldTypeWrapper != fieldType)
            return false;

        context.Emitter.Emit(OpCodes.Pop);
        context.Emitter.Emit(OpCodes.Pop);
        context.Emitter.Emit(OpCodes.Pop);
        context.Emitter.Emit(OpCodes.Newobj, context.Context.GetAtomicReferenceFieldUpdater(field));
        return true;
    }

    /// <summary>
    /// Replaces ikvm.runtime.Util.getInstanceTypeFromClass by the load of the System.Type, if the class is a constant.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitInstanceType(IntrinsicContext context)
    {
        if (context.GetClassConstant(0) is not { IsUnloadable: false } type)
            return false;

        context.Emitter.Emit(OpCodes.Pop);
        context.Emitter.Emit(OpCodes.Ldtoken, type.IsRemapped && type.IsFinal ? type.TypeAsTBD : type.TypeAsBaseType);
        context.Emitter.Emit(OpCodes.Call, context.Context.Context.CompilerFactory.GetTypeFromHandleMethod);
        return true;
    }

#if IMPORTER

    /// <summary>
    /// Replaces Reflection.getCallerClass by the class of the caller that the method gets as an argument.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitCallerClass(IntrinsicContext context)
    {
        var (caller, runtime) = (context.Caller, context.Context.Context);
        if (caller.HasCallerID)
        {
            EmitLoadCallerID(context);
            var getCallerClass = runtime.JavaBase.TypeOfIkvmInternalCallerID.GetMethod("getCallerClass", "()Ljava.lang.Class;", false);
            getCallerClass.Link();
            getCallerClass.EmitCallvirt(context.Emitter);
            return true;
        }

        if (RuntimeByteCodeJavaType.RequiresDynamicReflectionCallerClass(context.ClassFile.Name, caller.Name, caller.Signature))
        {
            // the usual method always throws an exception, so this has to be the one that looks at the stack
            var getCallerClass = runtime.ClassLoaderFactory.LoadClassCritical("sun.reflect.Reflection").GetMethod("getCallerClass", "(I)Ljava.lang.Class;", false);
            getCallerClass.Link();
            context.Emitter.EmitLdc_I4(2);
            getCallerClass.EmitCall(context.Emitter);
            return true;
        }

        context.Context.TypeWrapper.ClassLoader.Diagnostics.ReflectionCallerClassRequiresCallerID(context.ClassFile.Name, caller.Name, caller.Signature);
        return false;
    }

    /// <summary>
    /// Replaces ClassLoader.getClassLoader, if the class is the one of the caller. The argument that says who has called the method knows its class loader.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitCallerClassLoader(IntrinsicContext context)
    {
        if (!context.Caller.HasCallerID || context.GetStaticMethod(0) is not { Class: "sun.reflect.Reflection", Name: "getCallerClass" })
            return false;

        context.Emitter.Emit(OpCodes.Pop);
        EmitLoadCallerID(context);
        var getCallerClassLoader = context.Context.Context.JavaBase.TypeOfIkvmInternalCallerID.GetMethod("getCallerClassLoader", "()Ljava.lang.ClassLoader;", false);
        getCallerClassLoader.Link();
        getCallerClassLoader.EmitCallvirt(context.Emitter);
        return true;
    }

    /// <summary>
    /// Replaces ikvm.internal.CallerID.getCallerID by the argument that says who has called the method.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitCallerID(IntrinsicContext context)
    {
        if (!context.Caller.HasCallerID)
            throw new FatalCompilerErrorException(DiagnosticEvent.CallerIDRequiresHasCallerIDAnnotation());

        EmitLoadCallerID(context);
        return true;
    }

    /// <summary>
    /// Writes the load of the argument that says who has called the method. It is the last one.
    /// </summary>
    /// <param name="context"></param>
    static void EmitLoadCallerID(IntrinsicContext context)
    {
        var parameterCount = context.Caller.GetParametersForDefineMethod().Length;
        context.Emitter.EmitLdarg(context.Caller.IsStatic ? parameterCount - 1 : parameterCount);
    }

    /// <summary>
    /// Replaces Class.getPrimitiveClass by the creation of a class without a System.Type. Only the class library itself calls this method.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    static bool EmitPrimitiveClass(IntrinsicContext context)
    {
        context.Emitter.Emit(OpCodes.Pop);
        context.Emitter.Emit(OpCodes.Ldnull);
        var constructor = context.Context.Context.JavaBase.TypeOfJavaLangClass.GetMethod("<init>", "(Lcli.System.Type;)V", false);
        constructor.Link();
        constructor.EmitNewobj(context.Emitter);
        return true;
    }

#endif

}
