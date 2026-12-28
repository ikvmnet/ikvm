namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What a <see cref="CilVariable"/> holds, in terms of the Java code. Two variables with the same origin are never in use at the same time.
/// </summary>
/// <param name="Kind"></param>
/// <param name="Index">
/// The index of the local variable or of the argument, the position from the bottom of the operand stack, 0 or 1 for one of two compared
/// numbers, or for a local variable with a name a number that no other one has.
/// </param>
readonly record struct VariableOrigin(VariableOriginKind Kind, int Index = 0);
