using IKVM.ByteCode.Decoding;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Stands for a method in a class file that doesn't exist.
/// </summary>
/// <param name="Code">The bytes of its instructions.</param>
/// <param name="MaxLocals"></param>
/// <param name="ExceptionTable"></param>
readonly record struct FakeClassMethod(byte[] Code, int MaxLocals = 0, ExceptionHandlerTable ExceptionTable = default)
{

    /// <summary>
    /// Gets the depth that its operand stack can have.
    /// </summary>
    public int MaxStack { get; init; } = TestMethodDefinition.DefaultSize;

    /// <summary>
    /// Gets whether it is a constructor. Otherwise it is a static method.
    /// </summary>
    public bool IsConstructor { get; init; }

    /// <summary>
    /// Gets the types of its parameters.
    /// </summary>
    public FakeType[] ParameterTypes { get; init; } = [];

    /// <summary>
    /// Gets the type of its result. Without one it is void.
    /// </summary>
    public FakeType ReturnType { get; init; }

    /// <summary>
    /// Gets the content of its StackMapTable attribute.
    /// </summary>
    public byte[]? StackMapTable { get; init; }

}
