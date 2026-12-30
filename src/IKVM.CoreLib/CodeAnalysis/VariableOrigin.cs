namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What a local variable of the CIL is needed for. Two values with the same origin are never needed at the same time, so they can share one if they have
/// the same type.
/// </summary>
/// <param name="Kind"></param>
/// <param name="Index">
/// The index of the local variable or of the argument, the position from the bottom of the operand stack, 0 or 1 for one of two compared
/// numbers, or for a local variable with a name or with a new object a number that no other one has.
/// </param>
readonly record struct VariableOrigin(VariableOriginKind Kind, int Index = 0);
