using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Answers what the decoder asks, from plain data. What only the later steps ask isn't supported.
/// </summary>
readonly struct FakeClassSystem : IJvmClassSystem<FakeClass, FakeClassMethod>
{

    /// <inheritdoc />
    public ClassFormatVersion GetVersion(FakeClass jvmClass) => jvmClass.Version;

    /// <inheritdoc />
    public ConstantKind GetConstantKind(FakeClass jvmClass, int index) => index > 0 && index <= jvmClass.Constants.Length ? jvmClass.Constants[index - 1].Kind : ConstantKind.Unknown;

    /// <inheritdoc />
    public int GetInt32Bits(FakeClass jvmClass, int index) => (int)jvmClass.Constants[index - 1].Bits;

    /// <inheritdoc />
    public long GetInt64Bits(FakeClass jvmClass, int index) => jvmClass.Constants[index - 1].Bits;

    /// <inheritdoc />
    public string GetConstantName(FakeClass jvmClass, int index) => jvmClass.Constants[index - 1].Name;

    /// <inheritdoc />
    public ReadOnlySpan<byte> GetCode(FakeClassMethod method) => method.Code;

    /// <inheritdoc />
    public int GetMaxLocals(FakeClassMethod method) => method.MaxLocals;

    /// <inheritdoc />
    public ExceptionHandlerTable GetExceptionTable(FakeClassMethod method) => method.ExceptionTable;

    /// <inheritdoc />
    public int GetMaxStack(FakeClassMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public ReadOnlyMemory<byte>? GetStackMapTable(FakeClassMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public LineNumberTable GetLineNumberTable(FakeClassMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public LocalVariableTable GetLocalVariableTable(FakeClassMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsStatic(FakeClassMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsConstructor(FakeClassMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsSynchronized(FakeClassMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool IsLambdaForm(FakeClassMethod method) => throw new NotSupportedException();

}
