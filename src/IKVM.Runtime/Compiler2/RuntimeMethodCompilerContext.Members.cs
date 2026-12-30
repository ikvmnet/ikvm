using System;

using IKVM.Attributes;
using IKVM.ByteCode;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Runtime;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Tools.Importer;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
#endif

namespace IKVM.Runtime.Compiler2;

using LinkageError = IKVM.CoreLib.Compiler2.LinkageError;

/// <summary>
/// What the second compiler asks about the fields and methods that Java code uses, about those of .NET, and about the class that is being written.
/// </summary>
readonly partial struct RuntimeMethodCompilerContext
{

    #region Fields

    /// <inheritdoc />
    public bool IsNil(RuntimeJvmField field) => field.JavaField == null;

    /// <inheritdoc />
    public string GetName(RuntimeJvmField field) => field.JavaField.Name;

    /// <inheritdoc />
    public RuntimeJvmType GetDeclaringType(RuntimeJvmField field) => new(field.JavaField.DeclaringType);

    /// <inheritdoc />
    public RuntimeJvmType GetFieldType(RuntimeJvmField field) => new(field.JavaField.FieldTypeWrapper);

    /// <inheritdoc />
    public bool IsStatic(RuntimeJvmField field) => field.JavaField.IsStatic;

    /// <inheritdoc />
    public bool IsProtected(RuntimeJvmField field) => field.JavaField.IsProtected;

    /// <inheritdoc />
    public bool IsFinal(RuntimeJvmField field) => field.JavaField.IsFinal;

    /// <inheritdoc />
    public bool IsAccessibleFrom(RuntimeJvmField field, RuntimeJvmType referencedType, RuntimeJvmType caller) => IsAccessibleFrom(field.JavaField, referencedType.JavaType, caller.JavaType);

    /// <inheritdoc />
    public bool IsProtectedInOtherPackage(RuntimeJvmField field, RuntimeJvmType referencedType) => IsProtectedInOtherPackage(field.JavaField, referencedType.JavaType);

    /// <inheritdoc />
    public FieldAccessKind GetFieldAccessKind(RuntimeJvmField field) => field.JavaField.AccessKind;

    /// <inheritdoc />
    public void EmitGet(RuntimeJvmField field, CodeEmitter il) => field.JavaField.EmitGet(il);

    /// <inheritdoc />
    public void EmitSet(RuntimeJvmField field, CodeEmitter il) => field.JavaField.EmitSet(il);

    /// <inheritdoc />
    public void EmitSetWithoutBarrier(RuntimeJvmField field, CodeEmitter il) => field.JavaField.EmitSetWithoutBarrier(il);

    /// <summary>
    /// Gets whether the code of a class can use a member (JVMS 5.4.4).
    /// </summary>
    /// <param name="member"></param>
    /// <param name="referencedType">The class that the constant names. It has to be there.</param>
    /// <param name="caller"></param>
    /// <returns></returns>
    static bool IsAccessibleFrom(RuntimeJavaMember member, RuntimeJavaType referencedType, RuntimeJavaType caller)
    {
        // if the constant for a protected member names a superclass of the caller, the object is one of the caller's own
        var objectType = member.IsProtected && caller.IsSubTypeOf(referencedType) ? caller : referencedType;
        return member.IsAccessibleFrom(referencedType, caller, objectType);
    }

    /// <summary>
    /// Gets whether the current class can only use a member with its own objects, because a superclass in another package declares it as protected.
    /// </summary>
    /// <param name="member"></param>
    /// <param name="referencedType">The class that the constant names.</param>
    /// <returns></returns>
    bool IsProtectedInOtherPackage(RuntimeJavaMember member, RuntimeJavaType referencedType) =>
        member.IsProtected
        && !member.IsStatic
        && !referencedType.IsUnloadable
        && JavaType.IsSubTypeOf(referencedType)
        && !member.IsAccessibleFrom(referencedType, JavaType, referencedType)
        && member.IsAccessibleFrom(referencedType, JavaType, JavaType);

    #endregion

    #region Methods

    /// <inheritdoc />
    public bool IsNil(RuntimeJvmMethod method) => method.JavaMethod == null;

    /// <inheritdoc />
    public RuntimeJvmMethod GetMethod(RuntimeJvmType type, string name, string descriptor, bool inherit) => Link(type.JavaType.GetMethod(name, descriptor, inherit));

    /// <inheritdoc />
    public RuntimeJvmType FindDeclaringType(RuntimeJvmType type, string name, string descriptor) => new(type.JavaType.GetMethod(name, descriptor, inherit: true)?.DeclaringType);

    /// <inheritdoc />
    public string GetName(RuntimeJvmMethod method) => method.JavaMethod.Name;

    /// <inheritdoc />
    public string GetDescriptor(RuntimeJvmMethod method) => method.JavaMethod.Signature;

    /// <inheritdoc />
    public RuntimeJvmType GetDeclaringType(RuntimeJvmMethod method) => new(method.JavaMethod.DeclaringType);

    /// <inheritdoc />
    public int GetParameterCount(RuntimeJvmMethod method) => method.JavaMethod.GetParameters().Length;

    /// <inheritdoc />
    public RuntimeJvmType GetParameterType(RuntimeJvmMethod method, int index) => new(method.JavaMethod.GetParameters()[index]);

    /// <inheritdoc />
    public RuntimeJvmType GetReturnType(RuntimeJvmMethod method) => new(method.JavaMethod.ReturnType);

    /// <inheritdoc />
    public bool IsStatic(RuntimeJvmMethod method) => method.JavaMethod.IsStatic;

    /// <inheritdoc />
    public bool IsPrivate(RuntimeJvmMethod method) => method.JavaMethod.IsPrivate;

    /// <inheritdoc />
    public bool IsProtected(RuntimeJvmMethod method) => method.JavaMethod.IsProtected;

    /// <inheritdoc />
    public bool IsAbstract(RuntimeJvmMethod method) => method.JavaMethod.IsAbstract && (method.JavaMethod.GetMethod() == null || method.JavaMethod.GetMethod().IsAbstract);

    /// <inheritdoc />
    public bool IsConstructor(RuntimeJvmMethod method) => method.JavaMethod.IsConstructor;

    /// <inheritdoc />
    public bool IsVarArgs(RuntimeJvmMethod method) => (method.JavaMethod.Modifiers & Modifiers.VarArgs) != 0;

    /// <inheritdoc />
    public bool IsFinalizeOrClone(RuntimeJvmMethod method) => method.JavaMethod.IsFinalizeOrClone;

    /// <inheritdoc />
    public bool IsDynamicOnly(RuntimeJvmMethod method) => method.JavaMethod.IsDynamicOnly;

    /// <inheritdoc />
    public bool HasCallerID(RuntimeJvmMethod method) => method.JavaMethod.HasCallerID;

    /// <inheritdoc />
    public bool IsAccessibleFrom(RuntimeJvmMethod method, RuntimeJvmType referencedType, RuntimeJvmType caller) => IsAccessibleFrom(method.JavaMethod, referencedType.JavaType, caller.JavaType);

    /// <inheritdoc />
    public bool IsProtectedInOtherPackage(RuntimeJvmMethod method, RuntimeJvmType referencedType) => IsProtectedInOtherPackage(method.JavaMethod, referencedType.JavaType);

    /// <inheritdoc />
    public void EmitCall(RuntimeJvmMethod method, CodeEmitter il) => method.JavaMethod.EmitCall(il);

    /// <inheritdoc />
    public void EmitCallvirt(RuntimeJvmMethod method, CodeEmitter il) => method.JavaMethod.EmitCallvirt(il);

    /// <inheritdoc />
    public void EmitNewobj(RuntimeJvmMethod constructor, CodeEmitter il) => constructor.JavaMethod.EmitNewobj(il);

    /// <summary>
    /// Links a method, so that it can be called.
    /// </summary>
    /// <param name="method">The method, or <c>null</c> if there is none.</param>
    /// <returns></returns>
    static RuntimeJvmMethod Link(RuntimeJavaMethod method)
    {
        method?.Link();
        return new(method);
    }

    #endregion

    #region Loader constraints

    /// <inheritdoc />
    public string FindLoaderConstraintViolation(RuntimeJvmMethod method, RefConstantHandle constant)
    {
        var javaMethod = method.JavaMethod;
        var returnType = _classFile.Constants.GetReturnType(constant);
        if (!HasSameClrType(returnType, javaMethod.ReturnType))
            return CreateViolationMessage(javaMethod, constant, "return type", "a return type", javaMethod.ReturnType, returnType);

        var parameterTypes = _classFile.Constants.GetParameterTypes(constant);
        for (var i = 0; i < parameterTypes.Length; i++)
            if (!HasSameClrType(parameterTypes[i], javaMethod.GetParameters()[i]))
                return CreateViolationMessage(javaMethod, constant, "arg " + i, "an argument type", javaMethod.GetParameters()[i], parameterTypes[i]);

        return null;
    }

    /// <summary>
    /// Creates the message of the LinkageError for a class that means another type with a name than the class that declares a method. The importer
    /// stops.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="constant"></param>
    /// <param name="position"></param>
    /// <param name="kind"></param>
    /// <param name="actual">The type that the class of the method means.</param>
    /// <param name="expected">The type that the current class means.</param>
    /// <returns></returns>
    string CreateViolationMessage(RuntimeJavaMethod method, RefConstantHandle constant, string position, string kind, RuntimeJavaType actual, RuntimeJavaType expected)
    {
#if IMPORTER
        StaticCompiler.LinkageError("Method \"{2}.{3}{4}\" has " + kind + " \"{0}\" instead of type \"{1}\" as expected by \"{5}\"", actual, expected, _classFile.Constants.GetClassType(constant).Name, method.Name, method.Signature, JavaType.Name);
#endif
        return $"Loader constraints violated ({position}): {method.DeclaringType.Name}.{method.Name}{method.Signature}";
    }

    /// <summary>
    /// Gets whether two types are the same for .NET.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="other"></param>
    /// <returns></returns>
    static bool HasSameClrType(RuntimeJavaType type, RuntimeJavaType other)
    {
        if (type == other || type.IsUnloadable || other.IsUnloadable)
            return true;
#if NETFRAMEWORK
        return false;
#else
        // two class loaders can each have a class with the same name, and .NET doesn't care
        return type.Name == other.Name;
#endif
    }

    #endregion

    #region Methods that something else takes the place of

#if IMPORTER
    /// <inheritdoc />
    public bool HasReplacedMethods(RuntimeJvmClassMethod caller) => finishContext.GetReplacedMethods(caller.JavaMethod) != null;

    /// <inheritdoc />
    public RuntimeJvmMethod GetReplacement(RuntimeJvmClassMethod caller, RefConstantHandle constant)
    {
        // map.xml has the class that the constant names, even if a superclass declares the method
        var replaced = _classFile.GetMethodref(constant);
        foreach (var method in finishContext.GetReplacedMethods(caller.JavaMethod))
            if (method.Name == replaced.Name && method.Signature == replaced.Signature && method.DeclaringType == replaced.GetClassType())
                return Link(method);

        return default;
    }
#else
    /// <inheritdoc />
    public bool HasReplacedMethods(RuntimeJvmClassMethod caller) => false;

    /// <inheritdoc />
    public RuntimeJvmMethod GetReplacement(RuntimeJvmClassMethod caller, RefConstantHandle constant) => default;
#endif

    /// <inheritdoc />
    public bool IsIntrinsic(RuntimeJvmMethod method) => method.JavaMethod.IsIntrinsic;

    /// <inheritdoc />
    public bool EmitIntrinsic(RuntimeJvmMethod method, CodeEmitter il, RuntimeJvmClassMethod caller, IntrinsicArgument<RuntimeJvmType>[] arguments, bool isExecutedOnce) => method.JavaMethod.EmitIntrinsic(new IntrinsicContext(method.JavaMethod, finishContext, il, caller.JavaMethod, arguments, isExecutedOnce));

    /// <inheritdoc />
    public RuntimeJvmType GetIntrinsicResultType(RuntimeJvmMethod method, IntrinsicArgument<RuntimeJvmType>[] arguments) => new(UnsafeIntrinsics.GetResultType(method.JavaMethod, arguments));

    /// <inheritdoc />
    public RuntimeJvmMethod CreateMethodHandleMethod(RefConstantHandle constant, bool isLambdaForm) => new(new RuntimeMethodHandleJavaMethod(finishContext, GetConstantName(constant), GetConstantDescriptor(constant), _classFile.Constants.GetReturnType(constant), _classFile.Constants.GetParameterTypes(constant), isLambdaForm));

    #endregion

    #region .NET

    /// <inheritdoc />
    public bool IsSameClrType(Type first, Type second) => first == second;

    /// <inheritdoc />
    public Type GetCoreType(CoreType type) => Context.TypeSystem.GetCoreType(type);

    /// <inheritdoc />
    public MethodBase GetHelperMethod(HelperMethod method) => Context.TypeSystem.GetHelperMethod(method);

    /// <inheritdoc />
    public MethodBase GetHelperMethod(GenericHelperMethod method, Type typeArgument) => Context.TypeSystem.GetHelperMethod(method, typeArgument);

    /// <inheritdoc />
    public Type MakeJaggedArrayType(Type elementType, int dimensionCount) => RuntimeArrayJavaType.MakeArrayType(elementType, dimensionCount);

    /// <inheritdoc />
    public MethodBase GetDelegateConstructor(Type delegateType) => Context.MethodHandleUtil.GetDelegateConstructor(delegateType);

    /// <inheritdoc />
    public MethodBase GetDelegateInvokeMethod(Type delegateType) => Context.MethodHandleUtil.GetDelegateInvokeMethod(delegateType);

    /// <inheritdoc />
    public MethodBase[] GetArgumentPackConstructors(Type delegateType) => Context.MethodHandleUtil.GetPackedArgsConstructors(delegateType);

    #endregion

    #region The class that is being written

    /// <inheritdoc />
    public void ReportError(in LinkageError error, RuntimeJvmClassMethod method)
    {
        var diagnostics = JavaType.ClassLoader.Diagnostics;
        var methodName = _classFile.Name + "." + method.Method.Name + method.Method.Signature;
        switch (error.Error)
        {
            case HardError.NoClassDefFoundError:
                diagnostics.EmittedNoClassDefFoundError(methodName, error.Message);
                break;
            case HardError.IllegalAccessError or HardError.IllegalAccessException:
                diagnostics.EmittedIllegalAccessError(methodName, error.Message);
                break;
            case HardError.InstantiationError:
                diagnostics.EmittedInstantiationError(methodName, error.Message);
                break;
            case HardError.IncompatibleClassChangeError:
                diagnostics.EmittedIncompatibleClassChangeError(methodName, error.Message);
                break;
            case HardError.NoSuchFieldError:
                diagnostics.EmittedNoSuchFieldError(methodName, error.Message);
                break;
            case HardError.AbstractMethodError:
                diagnostics.EmittedAbstractMethodError(methodName, error.Message);
                break;
            case HardError.NoSuchMethodError:
                diagnostics.EmittedNoSuchMethodError(methodName, error.Message);
                break;
            case HardError.LinkageError:
                diagnostics.EmittedLinkageError(methodName, error.Message);
                break;
            default:
                throw new InvalidOperationException();
        }
    }

    /// <inheritdoc />
    public void EmitCallerID(CodeEmitter il, bool isLambdaForm) => finishContext.EmitCallerID(il, isLambdaForm);

    /// <inheritdoc />
    public void EmitHostCallerID(CodeEmitter il) => finishContext.EmitHostCallerID(il);

    /// <inheritdoc />
    public void EmitLiveObject(StringConstantHandle constant, CodeEmitter il) => finishContext.EmitLiveObjectLoad(il, _classFile.GetConstantPoolConstantLiveObject(constant.Slot));

    /// <inheritdoc />
    public FieldInfo GetMethodTypeField(MethodTypeConstantHandle constant) => finishContext.GetMethodTypeField(constant);

    /// <inheritdoc />
    public FieldInfo GetMethodTypeCacheField(MethodTypeConstantHandle constant) => finishContext.GetMethodTypeCacheField(constant);

    /// <inheritdoc />
    public FieldInfo GetMethodHandleCacheField(MethodHandleConstantHandle constant) => finishContext.GetMethodHandleCacheField(constant);

    /// <inheritdoc />
    public FieldInfo DefineDelegateField(Type delegateType) => finishContext.DefineMethodHandleInvokeCacheField(delegateType);

    /// <inheritdoc />
    public MethodBase DefineStub(ReadOnlySpan<RuntimeJvmType> parameterTypes, RuntimeJvmType returnType, bool takesAddress, out CodeEmitter il) => finishContext.DefineStub(returnType.JavaType, ToJavaTypes(parameterTypes), takesAddress, out il);

    /// <inheritdoc />
    public CallSiteDefinition<CodeEmitter, FieldInfo, MethodBase> DefineCallSite(Type delegateType, RuntimeJvmType returnType) => finishContext.DefineCallSite(delegateType, returnType.JavaType);

    /// <inheritdoc />
    public void FinishMethod(CodeEmitter il) => il.DoEmit();

    /// <inheritdoc />
    public bool EmitLambdaMetafactory(InvokeDynamicConstantHandle constant, CodeEmitter il) => finishContext.EmitLambdaMetafactory(il, constant);

    #endregion

}
