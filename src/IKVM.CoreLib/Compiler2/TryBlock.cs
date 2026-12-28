namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// A try block, which protects its instructions with one handler (the protected block of ECMA-335 I.12.4.2).
/// </summary>
/// <param name="Parent">The number of the block around it.</param>
/// <param name="Entry">The index of the entry in the exception table that it comes from.</param>
/// <param name="Handler">The index of the first instruction of the handler.</param>
/// <param name="CatchType">The constant for the class of the exceptions that the handler gets, or 0 for all of them.</param>
/// <param name="Start">The index of its first instruction.</param>
/// <param name="End">The index after its last instruction.</param>
/// <param name="Depth">How many blocks an instruction in it is in, not counting the method itself.</param>
readonly record struct TryBlock(int Parent, int Entry, int Handler, int CatchType, int Start, int End, int Depth);
