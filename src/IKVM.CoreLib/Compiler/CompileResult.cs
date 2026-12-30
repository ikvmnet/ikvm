using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Compiler;

/// <summary>
/// What the compiler reports about a method, besides the code that it writes.
/// </summary>
/// <param name="Error">
/// What is wrong with the method, a <see cref="VerifyException"/> or a <see cref="ClassFormatException"/>, or <c>null</c> if
/// it is valid. The code of an invalid method throws the error when the method is called.
/// </param>
/// <param name="CallsOthers">
/// Whether the method calls others, needs the runtime or may start a static initializer, so that Java code or a stack trace can
/// look for it on the stack.
/// </param>
internal readonly record struct CompileResult(LinkingException? Error, bool CallsOthers = false);
