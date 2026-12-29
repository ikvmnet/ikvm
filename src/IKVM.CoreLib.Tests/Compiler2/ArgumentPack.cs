namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// The last two arguments of a delegate that would have too many parameters without it.
/// </summary>
/// <typeparam name="T1"></typeparam>
/// <typeparam name="T2"></typeparam>
/// <param name="First"></param>
/// <param name="Second"></param>
public readonly record struct ArgumentPack<T1, T2>(T1 First, T2 Second);
