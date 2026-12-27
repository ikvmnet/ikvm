using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Compiler;

/// <summary>
/// What the compiler reports about a method, besides the code that it writes.
/// </summary>
/// <param name="Error">
/// What is wrong with the method, a <see cref="VerifyException"/> or a <see cref="ClassFormatException"/>, or <c>null</c> if
/// it is valid. The code of an invalid method throws the error when the method is called.
/// </param>
internal readonly record struct CompileResult(LinkingException? Error);
