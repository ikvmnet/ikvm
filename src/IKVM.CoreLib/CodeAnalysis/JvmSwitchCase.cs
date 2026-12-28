namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// A case of a switch instruction.
/// </summary>
/// <param name="Key">The value that selects the case.</param>
/// <param name="Target">The index of the instruction that the case branches to.</param>
readonly record struct JvmSwitchCase(int Key, int Target);
