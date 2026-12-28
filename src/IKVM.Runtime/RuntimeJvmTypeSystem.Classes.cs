using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.Runtime;

/// <summary>
/// Implements what the second compiler asks about a class file.
/// </summary>
readonly partial struct RuntimeJvmTypeSystem : IJvmClassSystem<RuntimeJvmClass, RuntimeJvmClassMethod>
{

    /// <inheritdoc />
    public ClassFormatVersion GetVersion(RuntimeJvmClass jvmClass) => jvmClass.ClassFile.Version;

    /// <inheritdoc />
    public ConstantKind GetConstantKind(RuntimeJvmClass jvmClass, int index) => jvmClass.ClassFile.Constants.GetKind(index);

    /// <inheritdoc />
    public int GetInt32Bits(RuntimeJvmClass jvmClass, int index) => jvmClass.ClassFile.Constants.GetInt32Bits(index);

    /// <inheritdoc />
    public long GetInt64Bits(RuntimeJvmClass jvmClass, int index) => jvmClass.ClassFile.Constants.GetInt64Bits(index);

    /// <inheritdoc />
    public string GetConstantName(RuntimeJvmClass jvmClass, int index) => jvmClass.ClassFile.Constants.GetName(index);

    /// <inheritdoc />
    public bool IsStatic(RuntimeJvmClassMethod method) => method.Method.IsStatic;

    /// <inheritdoc />
    public bool IsConstructor(RuntimeJvmClassMethod method) => method.Method.IsConstructor;

    /// <inheritdoc />
    public bool IsSynchronized(RuntimeJvmClassMethod method) => method.Method.IsSynchronized;

    /// <inheritdoc />
    public bool IsLambdaForm(RuntimeJvmClassMethod method) => method.Method.IsLambdaFormCompiled;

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

}
