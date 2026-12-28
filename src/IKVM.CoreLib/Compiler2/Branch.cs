namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// A branch from one instruction to another one.
/// </summary>
/// <param name="Source">The index of the instruction that branches.</param>
/// <param name="Target">The index of the instruction that it branches to.</param>
readonly record struct Branch(int Source, int Target);
