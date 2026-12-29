using System;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// The surroundings of a decoder that is tested alone: answers its questions from plain data.
/// </summary>
/// <param name="jvmClass"></param>
readonly struct FakeDecoderContext(FakeClass jvmClass) : IBytecodeDecoderContext<FakeClassMethod>
{

    /// <inheritdoc />
    public ClassFormatVersion Version => jvmClass.Version;

    /// <inheritdoc />
    public ReadOnlySpan<byte> GetCode(FakeClassMethod method) => method.Code;

    /// <inheritdoc />
    public int GetMaxLocals(FakeClassMethod method) => method.MaxLocals;

    /// <inheritdoc />
    public ExceptionHandlerTable GetExceptionTable(FakeClassMethod method) => method.ExceptionTable;

    /// <inheritdoc />
    public ConstantKind GetConstantKind(int constantIndex) => constantIndex > 0 && constantIndex <= jvmClass.Constants.Length ? jvmClass.Constants[constantIndex - 1].Kind : ConstantKind.Unknown;

    /// <inheritdoc />
    public int GetInt32Bits(int constantIndex) => (int)jvmClass.Constants[constantIndex - 1].Bits;

    /// <inheritdoc />
    public long GetInt64Bits(int constantIndex) => jvmClass.Constants[constantIndex - 1].Bits;

    /// <inheritdoc />
    public string GetConstantName(int constantIndex) => jvmClass.Constants[constantIndex - 1].Name;

    /// <inheritdoc />
    public string GetConstantDescriptor(int constantIndex) => jvmClass.Constants[constantIndex - 1].Descriptor;

}
