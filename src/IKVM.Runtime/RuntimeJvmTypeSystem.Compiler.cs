using System;
using System.Collections.Generic;

using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;

#if IMPORTER
using IKVM.Reflection;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
#endif

namespace IKVM.Runtime;

/// <summary>
/// Implements what the compiler asks about Java types and about .NET types, over the runtime's Java types. The class that is
/// being written is a <see cref="RuntimeByteCodeJavaType.FinishContext"/>.
/// </summary>
readonly partial struct RuntimeJvmTypeSystem :
    IJvmCompilerSystem<RuntimeByteCodeJavaType.FinishContext, RuntimeJvmTypeSystem, RuntimeJvmTypeSystem, RuntimeJavaType, RuntimeJavaMember, RuntimeJavaField, RuntimeJavaMethod, CodeEmitter, Type, FieldInfo, MethodBase>,
    IClrCompilerSystem<CodeEmitter, Type, MethodBase>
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
    public bool EmitIntrinsic(RuntimeJavaMethod method, RuntimeByteCodeJavaType.FinishContext compilingClass, CodeEmitter il, CodeInfo codeInfo, int opcodeIndex, RuntimeJavaMethod caller, ClassFile classFile, PassInstructions code, InstructionFlags[] flags) => method.EmitIntrinsic(new EmitIntrinsicContext(method, compilingClass, il, codeInfo, opcodeIndex, caller, classFile, code, flags));

    /// <inheritdoc />
    public void EmitCall(RuntimeJavaMethod method, CodeEmitter il) => method.EmitCall(il);

    /// <inheritdoc />
    public void EmitCallvirt(RuntimeJavaMethod method, CodeEmitter il) => method.EmitCallvirt(il);

    /// <inheritdoc />
    public void EmitNewobj(RuntimeJavaMethod method, CodeEmitter il) => method.EmitNewobj(il);

    /// <inheritdoc />
    public RuntimeJavaMethod CreateMethodHandleMethod(RuntimeByteCodeJavaType.FinishContext compilingClass, string name, string signature, RuntimeJavaType returnType, RuntimeJavaType[] args, bool lambdaFormCompiled) => new RuntimeMethodHandleJavaMethod(compilingClass, name, signature, returnType, args, lambdaFormCompiled);

    /// <inheritdoc />
    public RuntimeJavaMethod CreateStubMethod(RuntimeJavaType declaringType, string name, string signature, RuntimeJavaType returnType, RuntimeJavaType[] args, bool isStatic, MethodBase stub) => new RuntimeStubJavaMethod(declaringType, name, signature, returnType, args, isStatic, stub);

    #endregion

    #region .NET types

    /// <inheritdoc />
    public Type GetCoreType(CoreType type) => type switch
    {
        CoreType.Object => _context.Types.Object,
        CoreType.Exception => _context.Types.Exception,
        CoreType.Array => _context.Types.Array,
        CoreType.Int32 => _context.Types.Int32,
        CoreType.Boolean => _context.Types.Boolean,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    /// <inheritdoc />
    public MethodBase GetHelperMethod(HelperMethod method) => method switch
    {
        HelperMethod.DynamicLoadMethodType => _context.ByteCodeHelperMethods.DynamicLoadMethodType,
        HelperMethod.DynamicLoadMethodHandle => _context.ByteCodeHelperMethods.DynamicLoadMethodHandle,
        HelperMethod.DynamicMapException => _context.ByteCodeHelperMethods.DynamicMapException,
        HelperMethod.DynamicNewCheckOnly => _context.ByteCodeHelperMethods.DynamicNewCheckOnly,
        HelperMethod.DynamicMultianewarray => _context.ByteCodeHelperMethods.DynamicMultianewarray,
        HelperMethod.DynamicNewarray => _context.ByteCodeHelperMethods.DynamicNewarray,
        HelperMethod.DynamicAaload => _context.ByteCodeHelperMethods.DynamicAaload,
        HelperMethod.DynamicAastore => _context.ByteCodeHelperMethods.DynamicAastore,
        HelperMethod.DynamicCast => _context.ByteCodeHelperMethods.DynamicCast,
        HelperMethod.DynamicInstanceOf => _context.ByteCodeHelperMethods.DynamicInstanceOf,
        HelperMethod.Multianewarray => _context.ByteCodeHelperMethods.multianewarray,
        HelperMethod.MultianewarrayGhost => _context.ByteCodeHelperMethods.multianewarray_ghost,
        HelperMethod.L2f => _context.ByteCodeHelperMethods.l2f,
        HelperMethod.F2i => _context.ByteCodeHelperMethods.f2i,
        HelperMethod.D2i => _context.ByteCodeHelperMethods.d2i,
        HelperMethod.F2l => _context.ByteCodeHelperMethods.f2l,
        HelperMethod.D2l => _context.ByteCodeHelperMethods.d2l,
        HelperMethod.KeepAlive => _context.CompilerFactory.KeepAliveMethod,
        HelperMethod.SuppressFillInStackTrace => _context.CompilerFactory.SuppressFillInStackTraceMethod,
        HelperMethod.FixateException => _context.CompilerFactory.FixateExceptionMethod,
        HelperMethod.UnmapException => _context.CompilerFactory.UnmapExceptionMethod,
        HelperMethod.ObjectGetType => _context.CompilerFactory.GetTypeMethod,
        HelperMethod.ObjectToString => _context.CodeEmitterFactory.ObjectToStringMethod,
        HelperMethod.GetTypeFromHandle => _context.CompilerFactory.GetTypeFromHandleMethod,
        HelperMethod.MonitorEnter => _context.CodeEmitterFactory.MonitorEnterMethod,
        HelperMethod.MonitorExit => _context.CodeEmitterFactory.MonitorExitMethod,
        HelperMethod.ArrayClone => RuntimeArrayJavaType.GetCloneMethod(_context),
        HelperMethod.ArrayGetLength => _context.Types.Array.GetMethod("get_Length"),
        _ => throw new ArgumentOutOfRangeException(nameof(method)),
    };

    /// <inheritdoc />
    public MethodBase GetHelperMethod(GenericHelperMethod method, Type typeArgument)
    {
        var definition = method switch
        {
            GenericHelperMethod.MapException => _context.ByteCodeHelperMethods.MapException,
            GenericHelperMethod.AnewarrayGhost => _context.ByteCodeHelperMethods.anewarray_ghost,
            GenericHelperMethod.LoadMethodType => _context.ByteCodeHelperMethods.LoadMethodType,
            GenericHelperMethod.LinkIndyCallSite => _context.ByteCodeHelperMethods.LinkIndyCallSite,
            GenericHelperMethod.DynamicLinkIndyCallSite => _context.ByteCodeHelperMethods.DynamicLinkIndyCallSite,
            GenericHelperMethod.DynamicBinderMemberLookup => _context.ByteCodeHelperMethods.DynamicBinderMemberLookup,
            _ => throw new ArgumentOutOfRangeException(nameof(method)),
        };

        return definition.MakeGenericMethod(typeArgument);
    }

    /// <inheritdoc />
    public Type MakeJaggedArrayType(Type elementType, int dimensions) => RuntimeArrayJavaType.MakeArrayType(elementType, dimensions);

    /// <inheritdoc />
    public MethodBase GetDelegateInvokeMethod(Type delegateType) => _context.MethodHandleUtil.GetDelegateInvokeMethod(delegateType);

    /// <inheritdoc />
    public void EmitCallDelegateInvokeMethod(Type delegateType, CodeEmitter il) => _context.MethodHandleUtil.EmitCallDelegateInvokeMethod(il, delegateType);

    #endregion

}
