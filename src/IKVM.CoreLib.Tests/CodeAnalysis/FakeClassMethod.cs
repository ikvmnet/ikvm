using IKVM.ByteCode.Decoding;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Stands for a method in a class file that doesn't exist.
/// </summary>
/// <param name="Code">The bytes of its instructions.</param>
/// <param name="MaxLocals"></param>
/// <param name="ExceptionTable"></param>
readonly record struct FakeClassMethod(byte[] Code, int MaxLocals = 0, ExceptionHandlerTable ExceptionTable = default);
