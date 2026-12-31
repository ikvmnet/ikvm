using System;
using System.Collections.Generic;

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

/// <summary>
/// Implements what the compiler asks about Java types and about .NET types, over the runtime's Java types. The class that is
/// being written is a <see cref="RuntimeByteCodeJavaType.FinishContext"/>.
/// </summary>
readonly partial struct RuntimeJvmTypeSystem :
    IJvmCompilerSystem<RuntimeByteCodeJavaType.FinishContext, RuntimeJvmTypeSystem, RuntimeJvmTypeSystem, RuntimeJavaType, RuntimeJavaMember, RuntimeJavaField, RuntimeJavaMethod>,
    IClrCompilerSystem
{

    #region Java types and their members

    /// <inheritdoc />
    public RuntimeJavaType TypeOfCliSystemObject => _context.JavaBase.TypeOfCliSystemObject;

    /// <inheritdoc />
    public RuntimeJavaType TypeOfCliSystemException => _context.JavaBase.TypeOfCliSystemException;

    /// <inheritdoc />
    public RuntimeJavaType LoadClassCritical(string name) => _context.ClassLoaderFactory.LoadClassCritical(name);

    /// <inheritdoc />
    public bool IsGhost(RuntimeJavaType type) => type.IsGhost;

    /// <inheritdoc />
    public bool IsGhostArray(RuntimeJavaType type) => type.IsGhostArray;

    /// <inheritdoc />
    public bool IsArray(RuntimeJavaType type) => type.IsArray;

    /// <inheritdoc />
    public bool IsFinal(RuntimeJavaType type) => type.IsFinal;

    /// <inheritdoc />
    public bool IsRemapped(RuntimeJavaType type) => type.IsRemapped;

    /// <inheritdoc />
    public bool IsMapUnsafeException(RuntimeJavaType type) => type.IsMapUnsafeException;

    /// <inheritdoc />
    public bool IsAccessibleFrom(RuntimeJavaType type, RuntimeJavaType other) => type.IsAccessibleFrom(other);

    /// <inheritdoc />
    public RuntimeJavaType GetPublicBaseType(RuntimeJavaType type) => type.GetPublicBaseTypeWrapper();

    /// <inheritdoc />
    public Type GetClrType(RuntimeJavaType type) => type.TypeAsTBD;

    /// <inheritdoc />
    public Type TypeAsSignatureType(RuntimeJavaType type) => type.TypeAsSignatureType;

    /// <inheritdoc />
    public Type TypeAsLocalOrStackType(RuntimeJavaType type) => type.TypeAsLocalOrStackType;

    /// <inheritdoc />
    public Type TypeAsArrayType(RuntimeJavaType type) => type.TypeAsArrayType;

    /// <inheritdoc />
    public Type TypeAsBaseType(RuntimeJavaType type) => type.TypeAsBaseType;

    /// <inheritdoc />
    public Type TypeAsExceptionType(RuntimeJavaType type) => type.TypeAsExceptionType;

    /// <inheritdoc />
    public FieldInfo GetGhostRefField(RuntimeJavaType type) => type.GhostRefField;

    /// <inheritdoc />
    public Type CreateMethodHandleDelegateType(RuntimeJavaType[] args, RuntimeJavaType returnType) => _context.MethodHandleUtil.CreateMethodHandleDelegateType(args, returnType);

    /// <inheritdoc />
    public Type CreateDelegateTypeForLoadConstant(RuntimeJavaType[] args, RuntimeJavaType returnType) => _context.MethodHandleUtil.CreateDelegateTypeForLoadConstant(args, returnType);

    /// <inheritdoc />
    public void EmitConvStackTypeToSignatureType(RuntimeJavaType type, CodeEmitter il, RuntimeJavaType stackType) => type.EmitConvStackTypeToSignatureType(il, stackType);

    /// <inheritdoc />
    public void EmitConvSignatureTypeToStackType(RuntimeJavaType type, CodeEmitter il) => type.EmitConvSignatureTypeToStackType(il);

    /// <inheritdoc />
    public void EmitCheckcast(RuntimeJavaType type, CodeEmitter il) => type.EmitCheckcast(il);

    /// <inheritdoc />
    public void EmitAssertType(RuntimeJavaType type, CodeEmitter il) => type.EmitAssertType(il);

    /// <inheritdoc />
    public void EmitInstanceOf(RuntimeJavaType type, CodeEmitter il) => type.EmitInstanceOf(il);

    /// <inheritdoc />
    public void EmitBox(RuntimeJavaType type, CodeEmitter il) => type.EmitBox(il);

    /// <inheritdoc />
    public void EmitUnbox(RuntimeJavaType type, CodeEmitter il) => type.EmitUnbox(il);

    /// <inheritdoc />
    public void EmitClassLiteral(RuntimeJavaType type, CodeEmitter il) => type.EmitClassLiteral(il);

    /// <inheritdoc />
    public void EmitRunClassConstructor(RuntimeJavaType type, CodeEmitter il) => type.EmitRunClassConstructor(il);

    /// <inheritdoc />
    public void EmitThrow(RuntimeJavaType type, CodeEmitter il, string message = null) => type.EmitThrow(il, message);

    /// <inheritdoc />
    public string GetName(RuntimeJavaMember member) => member.Name;

    /// <inheritdoc />
    public string GetSignature(RuntimeJavaMember member) => member.Signature;

    /// <inheritdoc />
    public RuntimeJavaType GetDeclaringType(RuntimeJavaMember member) => member.DeclaringType;

    /// <inheritdoc />
    public bool IsStatic(RuntimeJavaMember member) => member.IsStatic;

    /// <inheritdoc />
    public bool IsPrivate(RuntimeJavaMember member) => member.IsPrivate;

    /// <inheritdoc />
    public bool IsProtected(RuntimeJavaMember member) => member.IsProtected;

    /// <inheritdoc />
    public bool IsFinal(RuntimeJavaMember member) => member.IsFinal;

    /// <inheritdoc />
    public void EmitGet(RuntimeJavaField field, CodeEmitter il) => field.EmitGet(il);

    /// <inheritdoc />
    public void EmitSet(RuntimeJavaField field, CodeEmitter il) => field.EmitSet(il);

    /// <inheritdoc />
    public RuntimeJavaType[] GetParameters(RuntimeJavaMethod method) => method.GetParameters();

    /// <inheritdoc />
    public bool IsConstructor(RuntimeJavaMethod method) => method.IsConstructor;

    /// <inheritdoc />
    public bool IsFinalizeOrClone(RuntimeJavaMethod method) => method.IsFinalizeOrClone;

    /// <inheritdoc />
    public bool IsDynamicOnly(RuntimeJavaMethod method) => method.IsDynamicOnly;

    /// <inheritdoc />
    public bool HasCallerID(RuntimeJavaMethod method) => method.HasCallerID;

    /// <inheritdoc />
    public bool IsIntrinsic(RuntimeJavaMethod method) => method.IsIntrinsic;

    /// <inheritdoc />
    public RuntimeJavaMethod[] GetReplacedMethods(RuntimeJavaMethod method)
    {
#if IMPORTER
        return ((RuntimeByteCodeJavaType)method.DeclaringType).GetReplacedMethodsFor(method);
#else
        return null;
#endif
    }

    /// <inheritdoc />
    public CodeInfo AnalyzeMethod(RuntimeJavaType host, RuntimeJavaType type, RuntimeJavaMethod method, ClassFile classFile, Method m, out UntangledExceptionTable exceptions, out List<string> hardErrors)
    {
        var classLoader = type.ClassLoader;
        if (classFile.MajorVersion < 51 && m.HasJsr)
            JsrInliner.InlineJsrs(classLoader, method, classFile, m);

        var verifier = _context.MethodAnalyzerFactory.Create(host, type, method, classFile, m, classLoader);
        exceptions = MethodAnalyzer.UntangleExceptionBlocks(_context, classFile, m);
        return verifier.GetCodeInfoAndErrors(exceptions, out hardErrors);
    }

    /// <inheritdoc />
    public bool EmitIntrinsic(RuntimeJavaMethod method, RuntimeByteCodeJavaType.FinishContext compilingClass, CodeEmitter il, CodeInfo codeInfo, int opcodeIndex, RuntimeJavaMethod caller, ClassFile classFile, PassInstructions code, InstructionFlags[] flags, out bool callsOthers)
    {
        var context = new EmitIntrinsicContext(method, compilingClass, il, codeInfo, opcodeIndex, caller, classFile, code, flags);
        var emitted = method.EmitIntrinsic(context);
        callsOthers = context.CallsOthers;
        return emitted;
    }

    /// <inheritdoc />
    public void EmitCall(RuntimeJavaMethod method, CodeEmitter il) => method.EmitCall(il);

    /// <inheritdoc />
    public void EmitCallvirt(RuntimeJavaMethod method, CodeEmitter il) => method.EmitCallvirt(il);

    /// <inheritdoc />
    public void EmitNewobj(RuntimeJavaMethod method, CodeEmitter il) => method.EmitNewobj(il);

    /// <inheritdoc />
    public RuntimeJavaMethod CreateMethodHandleMethod(RuntimeByteCodeJavaType.FinishContext compilingClass, string name, string signature, RuntimeJavaType returnType, RuntimeJavaType[] args, bool lambdaFormCompiled) => new RuntimeMethodHandleJavaMethod(compilingClass, name, signature, returnType, args, lambdaFormCompiled);

    /// <inheritdoc />
    public RuntimeJavaMethod CreateStubMethod(RuntimeJavaType declaringType, string name, string signature, RuntimeJavaType returnType, RuntimeJavaType[] args, bool isStatic, MethodInfo stub) => new RuntimeStubJavaMethod(declaringType, name, signature, returnType, args, isStatic, stub);

    #endregion

    #region .NET types

    /// <inheritdoc />
    public Types Types => _context.Types;

    /// <inheritdoc />
    public ByteCodeHelperMethods ByteCodeHelperMethods => _context.ByteCodeHelperMethods;

    /// <inheritdoc />
    public CompilerFactory CompilerFactory => _context.CompilerFactory;

    /// <inheritdoc />
    public IManagedTypeResolver Resolver => _context.Resolver;

    /// <inheritdoc />
    public MethodInfo GetDelegateInvokeMethod(Type delegateType) => _context.MethodHandleUtil.GetDelegateInvokeMethod(delegateType);

    /// <inheritdoc />
    public ConstructorInfo[] GetPackedArgsConstructors(Type delegateType) => _context.MethodHandleUtil.GetPackedArgsConstructors(delegateType);

    /// <inheritdoc />
    public ConstructorInfo GetDelegateConstructor(Type delegateType) => _context.MethodHandleUtil.GetDelegateConstructor(delegateType);

    /// <inheritdoc />
    public CodeEmitterFactory CodeEmitterFactory => _context.CodeEmitterFactory;

    /// <inheritdoc />
    public MethodBuilder DefineTypeInitializer(TypeBuilder typeBuilder) => ReflectUtil.DefineTypeInitializer(typeBuilder);

    #endregion

}
