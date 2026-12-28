using System.Globalization;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The position of an instruction in the code of a method, in bytes. The JVM specification also calls it pc.
/// </summary>
/// <remarks>
/// This is how a class file names an instruction, for example in the exception table (JVMS 4.7.3). The compiler numbers the instructions one after
/// the other instead. Such an index is an <c>int</c>, so the two can't be mixed up.
/// </remarks>
/// <param name="Value"></param>
readonly record struct BytecodeOffset(int Value)
{

    /// <summary>
    /// The number of bytes before the instruction.
    /// </summary>
    public readonly int Value = Value;

    /// <summary>
    /// Gets the offset that is a number of bytes further on.
    /// </summary>
    /// <param name="offset"></param>
    /// <param name="distance"></param>
    /// <returns></returns>
    public static BytecodeOffset operator +(BytecodeOffset offset, int distance) => new(offset.Value + distance);

    /// <summary>
    /// Gets whether one offset is before another one.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    public static bool operator <(BytecodeOffset first, BytecodeOffset second) => first.Value < second.Value;

    /// <summary>
    /// Gets whether one offset is after another one.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    public static bool operator >(BytecodeOffset first, BytecodeOffset second) => first.Value > second.Value;

    /// <summary>
    /// Gets whether one offset is before another one, or the same.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    public static bool operator <=(BytecodeOffset first, BytecodeOffset second) => first.Value <= second.Value;

    /// <summary>
    /// Gets whether one offset is after another one, or the same.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    public static bool operator >=(BytecodeOffset first, BytecodeOffset second) => first.Value >= second.Value;

    /// <inheritdoc />
    public override string ToString() => Value.ToString(CultureInfo.InvariantCulture);

}
