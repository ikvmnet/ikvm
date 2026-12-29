namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Stands for a method in a class file that doesn't exist.
/// </summary>
readonly record struct FakeClassMethod()
{

    /// <summary>
    /// Gets the bytes of its instructions. Only the decoder asks for them.
    /// </summary>
    public byte[] Code { get; init; } = [];

    /// <summary>
    /// Gets how many local variables it has.
    /// </summary>
    public int MaxLocals { get; init; }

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
    /// Gets its exception table as it is in a class file: the number of entries, and four numbers of two bytes for each (JVMS 4.7.3). Only the analyzer asks
    /// for it.
    /// </summary>
    public byte[] ExceptionTable { get; init; } = [0, 0];

    /// <summary>
    /// Gets the content of its StackMapTable attribute.
    /// </summary>
    public byte[]? StackMapTable { get; init; }

}
