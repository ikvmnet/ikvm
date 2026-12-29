using System;
using System.Buffers;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Linking;

#if IMPORTER
using IKVM.Reflection;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
#endif

namespace IKVM.Runtime.Compiler2;

/// <summary>
/// The surroundings of the second compiler: answers what it asks about the class that a <see cref="RuntimeByteCodeJavaType.FinishContext"/> writes.
/// </summary>
/// <param name="finishContext"></param>
readonly partial struct RuntimeMethodCompilerContext(RuntimeByteCodeJavaType.FinishContext finishContext) : IMethodCompilerContext<CodeEmitter, RuntimeJvmClassMethod, RuntimeJvmType, RuntimeJvmField, RuntimeJvmMethod, Type, FieldInfo, MethodBase>
{

    /// <summary>
    /// The class file of the class.
    /// </summary>
    readonly ClassFile _classFile = finishContext.ClassFile;

    /// <summary>
    /// Gets the class.
    /// </summary>
    RuntimeByteCodeJavaType JavaType => finishContext.TypeWrapper;

    /// <summary>
    /// Gets what all classes have in common.
    /// </summary>
    RuntimeContext Context => finishContext.Context;

    #region Settings

    /// <inheritdoc />
    public bool EmitsSymbols => JavaType.ClassLoader.EmitSymbols;

    /// <inheritdoc />
    public bool EmitsStackTraceInfo => JavaType.ClassLoader.EmitStackTraceInfo;

    /// <inheritdoc />
    public bool BindsDynamically => !JavaType.ClassLoader.DisableDynamicBinding;

    /// <inheritdoc />
    public bool ChecksFinalStores => JavaType.ClassLoader.StrictFinalFieldSemantics;

    /// <inheritdoc />
    public bool UsesExtendedPrecision => IsNetFramework;

    /// <inheritdoc />
    public bool IgnoresNopBeforeReturn => IsNetFramework;

    /// <summary>
    /// Gets whether the code is for .NET Framework. An assembly for it can be executed with 32 and with 64 bits, and what is done for one of them
    /// costs nothing in the other.
    /// </summary>
#if IMPORTER
    bool IsNetFramework => Context.CodeEmitterFactory.IsNetFramework;
#elif NETFRAMEWORK
    static bool IsNetFramework => true;
#else
    static bool IsNetFramework => false;
#endif

    #endregion

    #region Class

    /// <inheritdoc />
    public string ClassName => _classFile.Name;

    /// <inheritdoc />
    public ClassFormatVersion Version => _classFile.Version;

    /// <inheritdoc />
    public RuntimeJvmType CurrentClass => new(JavaType);

    /// <inheritdoc />
    public RuntimeJvmType HostClass => new(finishContext.HostClass ?? JavaType);

    /// <inheritdoc />
    public bool IsInJavaLangInvoke => Context.JavaBase.TypeOfJavaLangInvokeMethodHandle.IsPackageAccessibleFrom(JavaType);

    #endregion

    #region Method

    /// <inheritdoc />
    public string GetName(RuntimeJvmClassMethod method) => method.Method.Name;

    /// <inheritdoc />
    public string GetDescriptor(RuntimeJvmClassMethod method) => method.Method.Signature;

    /// <inheritdoc />
    public bool IsStatic(RuntimeJvmClassMethod method) => method.Method.IsStatic;

    /// <inheritdoc />
    public bool IsConstructor(RuntimeJvmClassMethod method) => method.Method.IsConstructor;

    /// <inheritdoc />
    public bool IsStaticInitializer(RuntimeJvmClassMethod method) => method.Method.IsClassInitializer;

    /// <inheritdoc />
    public bool IsSynchronized(RuntimeJvmClassMethod method) => method.Method.IsSynchronized;

    /// <inheritdoc />
    public bool IsLambdaForm(RuntimeJvmClassMethod method) => method.Method.IsLambdaFormCompiled;

    /// <inheritdoc />
    public int GetParameterCount(RuntimeJvmClassMethod method) => method.JavaMethod.GetParameters().Length;

    /// <inheritdoc />
    public RuntimeJvmType GetParameterType(RuntimeJvmClassMethod method, int index) => new(method.JavaMethod.GetParameters()[index]);

    /// <inheritdoc />
    public RuntimeJvmType GetReturnType(RuntimeJvmClassMethod method) => new(method.JavaMethod.ReturnType);

    /// <inheritdoc />
    public ReadOnlySpan<byte> GetCode(RuntimeJvmClassMethod method) => method.Method.CodeBytes;

    /// <inheritdoc />
    public int GetMaxStack(RuntimeJvmClassMethod method) => method.Method.MaxStack;

    /// <inheritdoc />
    public int GetMaxLocals(RuntimeJvmClassMethod method) => method.Method.MaxLocals;

    /// <inheritdoc />
    public ExceptionHandlerTable GetExceptionTable(RuntimeJvmClassMethod method) => method.Method.ExceptionHandlers;

    /// <inheritdoc />
    public ReadOnlySequence<byte>? GetStackMapTable(RuntimeJvmClassMethod method) => method.Method.StackMapTableBytes;

    /// <inheritdoc />
    public LineNumberTable GetLineNumberTable(RuntimeJvmClassMethod method) => method.Method.LineNumberTable;

    /// <inheritdoc />
    public LocalVariableTable GetLocalVariableTable(RuntimeJvmClassMethod method) => method.Method.LocalVariableTable;

    #endregion

    #region Constants

    /// <inheritdoc />
    public ConstantHandle GetConstant(int index) => _classFile.Constants.Get(index);

    /// <inheritdoc />
    public bool IsLiveObject(StringConstantHandle constant) => _classFile.GetConstantPoolConstantType(constant) == ConstantType.LiveObject;

    /// <inheritdoc />
    public int GetInt32Bits(ConstantHandle constant) => _classFile.Constants.GetInt32Bits(constant);

    /// <inheritdoc />
    public long GetInt64Bits(ConstantHandle constant) => _classFile.Constants.GetInt64Bits(constant);

    /// <inheritdoc />
    public string GetString(StringConstantHandle constant) => _classFile.GetConstantPoolConstantString(constant);

    /// <inheritdoc />
    public string GetUtf8(Utf8ConstantHandle constant) => _classFile.GetConstantPoolUtf8String(constant);

    /// <inheritdoc />
    public string GetConstantName(ConstantHandle constant) => _classFile.Constants.GetName(constant);

    /// <inheritdoc />
    public string GetConstantDescriptor(ConstantHandle constant) => _classFile.Constants.GetDescriptor(constant);

    /// <inheritdoc />
    /// <remarks>
    /// No class file with a dynamic constant gets here, because <see cref="ClassFile"/> refuses it.
    /// </remarks>
    public string GetConstantDescriptor(DynamicConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public string GetConstantClassName(RefConstantHandle constant) => _classFile.Constants.GetClassName(constant);

    /// <inheritdoc />
    public RuntimeJvmType GetClass(ClassConstantHandle constant) => new(_classFile.GetConstantPoolClassType(constant));

    /// <inheritdoc />
    public RuntimeJvmType GetClass(RefConstantHandle constant) => new(_classFile.Constants.GetClassType(constant));

    /// <inheritdoc />
    public RuntimeJvmField GetField(FieldrefConstantHandle constant) => new(_classFile.GetFieldref(constant).GetField());

    /// <inheritdoc />
    public RuntimeJvmType GetFieldType(FieldrefConstantHandle constant) => new(_classFile.GetFieldref(constant).GetFieldType());

    /// <inheritdoc />
    /// <remarks>
    /// No class file with a dynamic constant gets here, because <see cref="ClassFile"/> refuses it.
    /// </remarks>
    public RuntimeJvmType GetDynamicConstantType(DynamicConstantHandle constant) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsDisabledAssertionStatus(FieldrefConstantHandle constant) => _classFile.IsDisabledAssertionStatus(_classFile.GetFieldref(constant));

    /// <inheritdoc />
    public RuntimeJvmMethod GetMethod(RefConstantHandle constant) => new(_classFile.GetMethodref(constant).GetMethod());

    /// <inheritdoc />
    public RuntimeJvmMethod GetSpecialMethod(RefConstantHandle constant) => new(_classFile.GetMethodref(constant).GetMethodForInvokespecial());

    /// <inheritdoc />
    public int GetParameterCount(ConstantHandle constant) => _classFile.Constants.GetParameterTypes(constant).Length;

    /// <inheritdoc />
    public RuntimeJvmType GetParameterType(ConstantHandle constant, int index) => new(_classFile.Constants.GetParameterTypes(constant)[index]);

    /// <inheritdoc />
    public RuntimeJvmType GetReturnType(ConstantHandle constant) => new(_classFile.Constants.GetReturnType(constant));

    /// <inheritdoc />
    public MethodHandleKind GetMethodHandleKind(MethodHandleConstantHandle constant) => _classFile.GetConstantPoolConstantMethodHandle(constant).Kind;

    /// <inheritdoc />
    public RefConstantHandle GetMethodHandleReference(MethodHandleConstantHandle constant) => _classFile.GetConstantPoolConstantMethodHandle(constant).Reference;

    /// <inheritdoc />
    public MethodHandleConstantHandle GetBootstrapMethodHandle(InvokeDynamicConstantHandle constant) => GetBootstrapMethod(constant).Method;

    /// <inheritdoc />
    public int GetBootstrapArgumentCount(InvokeDynamicConstantHandle constant) => GetBootstrapMethod(constant).Arguments.Count;

    /// <inheritdoc />
    public ConstantHandle GetBootstrapArgument(InvokeDynamicConstantHandle constant, int index) => GetConstant(GetBootstrapMethod(constant).Arguments[index].Slot);

    /// <summary>
    /// Gets the bootstrap method of a call site.
    /// </summary>
    /// <param name="constant">The constant for the call site.</param>
    /// <returns></returns>
    BootstrapMethod GetBootstrapMethod(InvokeDynamicConstantHandle constant) => _classFile.GetBootstrapMethod(_classFile.GetInvokeDynamic(constant).BootstrapMethod);

    #endregion

}
