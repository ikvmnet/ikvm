using IKVM.CoreLib.Runtime;

namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// An error that Java throws when an instruction is executed which refers to something that it can't use (JVMS 5.4).
/// </summary>
/// <param name="Error"></param>
/// <param name="Message"></param>
readonly record struct LinkageError(HardError Error, string Message);
