using System;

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
    public ReadOnlyMemory<byte>? GetStackMapTable(RuntimeJvmClassMethod method) => method.Method.StackMapTableBytes;

    /// <inheritdoc />
    public LineNumberTable GetLineNumberTable(RuntimeJvmClassMethod method) => method.Method.LineNumberTable;

    /// <inheritdoc />
    public LocalVariableTable GetLocalVariableTable(RuntimeJvmClassMethod method) => method.Method.LocalVariableTable;

    #endregion

    #region Constants

    /// <inheritdoc />
    public ConstantKind GetConstantKind(int constantIndex) => _classFile.Constants.GetKind(constantIndex);

    /// <inheritdoc />
    public bool IsLiveObject(int constantIndex) => _classFile.GetConstantPoolConstantType(constantIndex) == ConstantType.LiveObject;

    /// <inheritdoc />
    public int GetInt32Bits(int constantIndex) => _classFile.Constants.GetInt32Bits(constantIndex);

    /// <inheritdoc />
    public long GetInt64Bits(int constantIndex) => _classFile.Constants.GetInt64Bits(constantIndex);

    /// <inheritdoc />
    public string GetString(int constantIndex) => _classFile.GetConstantPoolConstantString(constantIndex);

    /// <inheritdoc />
    public string GetUtf8(int constantIndex) => _classFile.GetConstantPoolUtf8String(new((ushort)constantIndex));

    /// <inheritdoc />
    public string GetConstantName(int constantIndex) => _classFile.Constants.GetName(constantIndex);

    /// <inheritdoc />
    public string GetConstantDescriptor(int constantIndex) => _classFile.Constants.GetDescriptor(constantIndex);

    /// <inheritdoc />
    public string GetConstantClassName(int constantIndex) => _classFile.Constants.GetClassName(constantIndex);

    /// <inheritdoc />
    public RuntimeJvmType GetClass(int constantIndex) => new(_classFile.Constants.GetClassType(constantIndex));

    /// <inheritdoc />
    public RuntimeJvmField? GetField(int constantIndex) => _classFile.GetFieldref((ushort)constantIndex).GetField() is { } field ? new(field) : null;

    /// <inheritdoc />
    public RuntimeJvmType GetFieldType(int constantIndex) => new(_classFile.GetFieldref((ushort)constantIndex).GetFieldType());

    /// <inheritdoc />
    public bool IsDisabledAssertionStatus(int constantIndex) => _classFile.IsDisabledAssertionStatus(_classFile.GetFieldref((ushort)constantIndex));

    /// <inheritdoc />
    public RuntimeJvmMethod? GetMethod(int constantIndex) => _classFile.GetMethodref(constantIndex).GetMethod() is { } method ? new(method) : null;

    /// <inheritdoc />
    public RuntimeJvmMethod? GetSpecialMethod(int constantIndex) => _classFile.GetMethodref(constantIndex).GetMethodForInvokespecial() is { } method ? new(method) : null;

    /// <inheritdoc />
    public int GetParameterCount(int constantIndex) => _classFile.Constants.GetParameterTypes(constantIndex).Length;

    /// <inheritdoc />
    public RuntimeJvmType GetParameterType(int constantIndex, int index) => new(_classFile.Constants.GetParameterTypes(constantIndex)[index]);

    /// <inheritdoc />
    public RuntimeJvmType GetReturnType(int constantIndex) => new(_classFile.Constants.GetReturnType(constantIndex));

    /// <inheritdoc />
    public MethodHandleKind GetMethodHandleKind(int constantIndex) => _classFile.GetConstantPoolConstantMethodHandle((ushort)constantIndex).Kind;

    /// <inheritdoc />
    public int GetMethodHandleReference(int constantIndex) => _classFile.GetConstantPoolConstantMethodHandle((ushort)constantIndex).Reference.Slot;

    /// <inheritdoc />
    public int GetBootstrapMethodHandle(int constantIndex) => GetBootstrapMethod(constantIndex).Method.Slot;

    /// <inheritdoc />
    public int GetBootstrapArgumentCount(int constantIndex) => GetBootstrapMethod(constantIndex).Arguments.Count;

    /// <inheritdoc />
    public int GetBootstrapArgument(int constantIndex, int index) => GetBootstrapMethod(constantIndex).Arguments[index].Slot;

    /// <summary>
    /// Gets the bootstrap method of a call site.
    /// </summary>
    /// <param name="constantIndex">The constant for the call site.</param>
    /// <returns></returns>
    BootstrapMethod GetBootstrapMethod(int constantIndex) => _classFile.GetBootstrapMethod(_classFile.GetInvokeDynamic(new((ushort)constantIndex)).BootstrapMethod);

    #endregion

}
