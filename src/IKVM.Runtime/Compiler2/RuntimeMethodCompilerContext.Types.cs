using System;

using IKVM.Attributes;
using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

#if IMPORTER
using IKVM.Reflection;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
#endif

namespace IKVM.Runtime.Compiler2;

/// <summary>
/// What the second compiler asks about Java types, and which types of .NET stand for them.
/// </summary>
readonly partial struct RuntimeMethodCompilerContext
{

    #region Well-known types

    /// <inheritdoc />
    public RuntimeJvmType TypeOfJavaLangObject => new(Context.JavaBase.TypeOfJavaLangObject);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfJavaLangThrowable => new(Context.JavaBase.TypeOfjavaLangThrowable);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfJavaLangString => new(Context.JavaBase.TypeOfJavaLangString);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfJavaLangClass => new(Context.JavaBase.TypeOfJavaLangClass);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfJavaLangInvokeMethodHandle => new(Context.JavaBase.TypeOfJavaLangInvokeMethodHandle);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfJavaLangInvokeMethodType => new(Context.JavaBase.TypeOfJavaLangInvokeMethodType);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfCliSystemObject => new(Context.JavaBase.TypeOfCliSystemObject);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfCliSystemException => new(Context.JavaBase.TypeOfCliSystemException);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfVoid => new(Context.PrimitiveJavaTypeFactory.VOID);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfBoolean => new(Context.PrimitiveJavaTypeFactory.BOOLEAN);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfByte => new(Context.PrimitiveJavaTypeFactory.BYTE);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfChar => new(Context.PrimitiveJavaTypeFactory.CHAR);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfShort => new(Context.PrimitiveJavaTypeFactory.SHORT);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfInt => new(Context.PrimitiveJavaTypeFactory.INT);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfLong => new(Context.PrimitiveJavaTypeFactory.LONG);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfFloat => new(Context.PrimitiveJavaTypeFactory.FLOAT);

    /// <inheritdoc />
    public RuntimeJvmType TypeOfDouble => new(Context.PrimitiveJavaTypeFactory.DOUBLE);

    /// <inheritdoc />
    public RuntimeJvmType LoadClass(string name) => new(Context.ClassLoaderFactory.LoadClassCritical(name));

    #endregion

    #region Types

    /// <inheritdoc />
    public bool IsNil(RuntimeJvmType type) => type.JavaType == null;

    /// <inheritdoc />
    public JvmTypeKind GetKind(RuntimeJvmType type) => type.JavaType.Kind;

    /// <inheritdoc />
    public bool IsSameType(RuntimeJvmType first, RuntimeJvmType second) => first.JavaType == second.JavaType;

    /// <inheritdoc />
    public string GetName(RuntimeJvmType type) => type.JavaType.Name;

    /// <inheritdoc />
    public string GetDescriptor(RuntimeJvmType type) => type.JavaType.SignatureName;

    /// <inheritdoc />
    public bool IsUnloadable(RuntimeJvmType type) => type.JavaType.IsUnloadable;

    /// <inheritdoc />
    public bool IsPrimitive(RuntimeJvmType type) => type.JavaType.IsPrimitive;

    /// <inheritdoc />
    public bool IsInterface(RuntimeJvmType type) => type.JavaType.IsInterface;

    /// <inheritdoc />
    public bool IsInterfaceOrInterfaceArray(RuntimeJvmType type) => type.JavaType.IsInterfaceOrInterfaceArray;

    /// <inheritdoc />
    public bool IsAbstract(RuntimeJvmType type) => (type.JavaType.Modifiers & (Modifiers.Abstract | Modifiers.Interface)) != 0;

    /// <inheritdoc />
    public bool IsFinal(RuntimeJvmType type) => type.JavaType.IsFinal;

    /// <inheritdoc />
    public bool IsNonPrimitiveValueType(RuntimeJvmType type) => type.JavaType.IsNonPrimitiveValueType;

    /// <inheritdoc />
    public bool IsGhost(RuntimeJvmType type) => type.JavaType.IsGhost;

    /// <inheritdoc />
    public bool IsGhostArray(RuntimeJvmType type) => type.JavaType.IsGhostArray;

    /// <inheritdoc />
    public bool IsRemapped(RuntimeJvmType type) => type.JavaType.IsRemapped;

    /// <inheritdoc />
    public bool IsClrType(RuntimeJvmType type) => type.JavaType is RuntimeManagedJavaType;

    /// <inheritdoc />
    public bool IsMapUnsafeException(RuntimeJvmType type) => type.JavaType.IsMapUnsafeException;

    #endregion

    #region Classes

    /// <inheritdoc />
    public RuntimeJvmType GetBaseType(RuntimeJvmType type) => new(type.JavaType.BaseTypeWrapper);

    /// <inheritdoc />
    public bool HasUnloadableBaseType(RuntimeJvmType type) =>
#if IMPORTER
        Context.TypeSystem.HasUnloadableBaseType(type.JavaType);
#else
        false;
#endif

    /// <inheritdoc />
    public bool IsSubTypeOf(RuntimeJvmType type, RuntimeJvmType baseType) => type.JavaType.IsSubTypeOf(baseType.JavaType);

    /// <inheritdoc />
    public bool ImplementsInterface(RuntimeJvmType type, RuntimeJvmType interfaceType) => type.JavaType.ImplementsInterface(interfaceType.JavaType);

    /// <inheritdoc />
    public bool NamesInterface(RuntimeJvmType type, RuntimeJvmType interfaceType) => Array.IndexOf(type.JavaType.Interfaces, interfaceType.JavaType) >= 0;

    /// <inheritdoc />
    public bool IsAssignableTo(RuntimeJvmType type, RuntimeJvmType target) => type.JavaType.IsAssignableTo(target.JavaType);

    /// <inheritdoc />
    public bool IsAccessibleFrom(RuntimeJvmType type, RuntimeJvmType caller) => type.JavaType.IsAccessibleFrom(caller.JavaType);

    /// <inheritdoc />
    public RuntimeJvmType GetPublicBaseType(RuntimeJvmType type) => new(type.JavaType.GetPublicBaseTypeWrapper());

    #endregion

    #region Arrays

    /// <inheritdoc />
    public RuntimeJvmType GetComponentType(RuntimeJvmType arrayType) => new(arrayType.JavaType.ElementTypeWrapper);

    /// <inheritdoc />
    public RuntimeJvmType MakeArrayType(RuntimeJvmType componentType) => new(Context.TypeSystem.MakeArrayType(componentType.JavaType, 1));

    /// <inheritdoc />
    public RuntimeJvmType CreateUnloadableType(string name) => new(new RuntimeUnloadableJavaType(Context, name));

    #endregion

    #region .NET types of Java types

    /// <inheritdoc />
    public bool IsInSameAssembly(RuntimeJvmType type)
    {
        // The factory of a class loader has the assembly that its classes are written to. The assemblies themselves can't be compared, because that of a
        // finished type isn't equal to the one that is still being written.
        var javaType = type.JavaType.IsArray ? type.JavaType.GetUltimateElementTypeWrapper() : type.JavaType;
        return javaType is RuntimeByteCodeJavaType && javaType.ClassLoader.GetTypeWrapperFactory() == JavaType.ClassLoader.GetTypeWrapperFactory();
    }

    /// <inheritdoc />
    public Type GetClrType(RuntimeJvmType type) => type.JavaType.TypeAsTBD;

    /// <inheritdoc />
    public Type TypeAsSignatureType(RuntimeJvmType type) => type.JavaType.TypeAsSignatureType;

    /// <inheritdoc />
    public Type TypeAsLocalOrStackType(RuntimeJvmType type) => type.JavaType.TypeAsLocalOrStackType;

    /// <inheritdoc />
    public Type TypeAsArrayType(RuntimeJvmType type) => type.JavaType.TypeAsArrayType;

    /// <inheritdoc />
    public Type TypeAsBaseType(RuntimeJvmType type) => type.JavaType.TypeAsBaseType;

    /// <inheritdoc />
    public Type TypeAsExceptionType(RuntimeJvmType type) => type.JavaType.TypeAsExceptionType;

    /// <inheritdoc />
    public FieldInfo GetGhostRefField(RuntimeJvmType type) => type.JavaType.GhostRefField;

    /// <inheritdoc />
    public Type GetDelegateType(ReadOnlySpan<RuntimeJvmType> parameterTypes, RuntimeJvmType returnType) => Context.MethodHandleUtil.CreateMethodHandleDelegateType(ToJavaTypes(parameterTypes), returnType.JavaType);

    /// <inheritdoc />
    public Type GetMethodTypeDelegate(InvokeDynamicConstantHandle constant) => Context.MethodHandleUtil.CreateDelegateTypeForLoadConstant(_classFile.Constants.GetParameterTypes(constant), _classFile.Constants.GetReturnType(constant));

    /// <summary>
    /// Gets the types that several handles stand for.
    /// </summary>
    /// <param name="types"></param>
    /// <returns></returns>
    static RuntimeJavaType[] ToJavaTypes(ReadOnlySpan<RuntimeJvmType> types)
    {
        var javaTypes = new RuntimeJavaType[types.Length];
        for (var i = 0; i < javaTypes.Length; i++)
            javaTypes[i] = types[i].JavaType;

        return javaTypes;
    }

    #endregion

    #region Code for Java types

    /// <inheritdoc />
    public void EmitConvStackTypeToSignatureType(RuntimeJvmType type, CodeEmitter il) => type.JavaType.EmitConvStackTypeToSignatureType(il, type.JavaType);

    /// <inheritdoc />
    public void EmitConvSignatureTypeToStackType(RuntimeJvmType type, CodeEmitter il) => type.JavaType.EmitConvSignatureTypeToStackType(il);

    /// <inheritdoc />
    public void EmitCheckcast(RuntimeJvmType type, CodeEmitter il) => type.JavaType.EmitCheckcast(il);

    /// <inheritdoc />
    public void EmitAssertType(RuntimeJvmType type, CodeEmitter il) => type.JavaType.EmitAssertType(il);

    /// <inheritdoc />
    public void EmitInstanceOf(RuntimeJvmType type, CodeEmitter il) => type.JavaType.EmitInstanceOf(il);

    /// <inheritdoc />
    public void EmitBox(RuntimeJvmType type, CodeEmitter il) => type.JavaType.EmitBox(il);

    /// <inheritdoc />
    public void EmitUnbox(RuntimeJvmType type, CodeEmitter il) => type.JavaType.EmitUnbox(il);

    /// <inheritdoc />
    public void EmitClassLiteral(RuntimeJvmType type, CodeEmitter il) => type.JavaType.EmitClassLiteral(il);

    /// <inheritdoc />
    public void EmitDynamicClassLiteral(RuntimeJvmType type, CodeEmitter il, bool isLambdaForm) => finishContext.EmitDynamicClassLiteral(il, type.JavaType, isLambdaForm);

    /// <inheritdoc />
    public void EmitRunClassConstructor(RuntimeJvmType type, CodeEmitter il) => type.JavaType.EmitRunClassConstructor(il);

    /// <inheritdoc />
    public void EmitThrow(RuntimeJvmType type, CodeEmitter il, string message) => type.JavaType.EmitThrow(il, message);

    #endregion

}
