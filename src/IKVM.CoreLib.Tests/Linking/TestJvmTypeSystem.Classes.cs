using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Tests.Linking;

/// <summary>
/// Implements what the second compiler asks about a class file.
/// </summary>
readonly partial struct TestJvmTypeSystem : IJvmClassSystem<TestJvmClass, TestJvmClassMethod>
{

    /// <inheritdoc />
    public ClassFormatVersion GetVersion(TestJvmClass jvmClass) => jvmClass.ClassFile.Version;

    /// <inheritdoc />
    public ConstantKind GetConstantKind(TestJvmClass jvmClass, int index) => jvmClass.ClassFile.Constants.GetKind(index);

    /// <inheritdoc />
    public int GetInt32Bits(TestJvmClass jvmClass, int index) => jvmClass.ClassFile.Constants.GetInt32Bits(index);

    /// <inheritdoc />
    public long GetInt64Bits(TestJvmClass jvmClass, int index) => jvmClass.ClassFile.Constants.GetInt64Bits(index);

    /// <inheritdoc />
    public string GetConstantName(TestJvmClass jvmClass, int index) => jvmClass.ClassFile.Constants.GetName(index);

    /// <inheritdoc />
    public bool IsStatic(TestJvmClassMethod method) => method.Method.IsStatic;

    /// <inheritdoc />
    public bool IsConstructor(TestJvmClassMethod method) => method.Method.IsConstructor;

    /// <inheritdoc />
    public bool IsSynchronized(TestJvmClassMethod method) => method.Method.IsSynchronized;

    /// <inheritdoc />
    public bool IsLambdaForm(TestJvmClassMethod method) => method.Method.IsLambdaFormCompiled;

    /// <inheritdoc />
    public ReadOnlySpan<byte> GetCode(TestJvmClassMethod method) => method.Method.CodeBytes;

    /// <inheritdoc />
    public int GetMaxStack(TestJvmClassMethod method) => method.Method.MaxStack;

    /// <inheritdoc />
    public int GetMaxLocals(TestJvmClassMethod method) => method.Method.MaxLocals;

    /// <inheritdoc />
    public ExceptionHandlerTable GetExceptionTable(TestJvmClassMethod method) => method.Method.ExceptionHandlers;

    /// <inheritdoc />
    public ReadOnlyMemory<byte>? GetStackMapTable(TestJvmClassMethod method) => method.Method.StackMapTableBytes;

    /// <inheritdoc />
    public LineNumberTable GetLineNumberTable(TestJvmClassMethod method) => method.Method.LineNumberTable;

    /// <inheritdoc />
    public LocalVariableTable GetLocalVariableTable(TestJvmClassMethod method) => method.Method.LocalVariableTable;

}
