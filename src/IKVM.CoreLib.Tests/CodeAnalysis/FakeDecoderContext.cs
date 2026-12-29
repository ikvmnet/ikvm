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
    public ExceptionHandlerTable GetExceptionTable(FakeClassMethod method) => default;

    /// <inheritdoc />
    public ConstantHandle GetConstant(int index) => index > 0 && index <= jvmClass.Constants.Length ? new(jvmClass.Constants[index - 1].Kind, (ushort)index) : default;

    /// <inheritdoc />
    public int GetInt32Bits(ConstantHandle constant) => (int)jvmClass.Constants[constant.Slot - 1].Bits;

    /// <inheritdoc />
    public long GetInt64Bits(ConstantHandle constant) => jvmClass.Constants[constant.Slot - 1].Bits;

    /// <inheritdoc />
    public string GetConstantName(ConstantHandle constant) => jvmClass.Constants[constant.Slot - 1].Name;

    /// <inheritdoc />
    public string GetConstantDescriptor(DynamicConstantHandle constant) => jvmClass.Constants[constant.Slot - 1].Descriptor;

}
