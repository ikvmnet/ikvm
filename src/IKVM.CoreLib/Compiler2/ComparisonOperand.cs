namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// What a value is compared with.
/// </summary>
enum ComparisonOperand : byte
{

    /// <summary>
    /// Another value, which is above it on the stack.
    /// </summary>
    Value,

    /// <summary>
    /// The number 0, which isn't on the stack.
    /// </summary>
    Zero,

    /// <summary>
    /// The null reference, which isn't on the stack.
    /// </summary>
    Null,

}
