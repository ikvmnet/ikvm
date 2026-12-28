using System;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The code of a method violates the constraints of the JVM specification (JVMS 4.9 and 4.10). Java reports this as a VerifyError.
/// </summary>
sealed class BytecodeVerificationException : Exception
{

    /// <summary>
    /// Initializes a new instance for an error that doesn't belong to a certain instruction.
    /// </summary>
    /// <param name="message"></param>
    public BytecodeVerificationException(string message) :
        base(message)
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="offset">The bytecode offset of the instruction that is wrong.</param>
    /// <param name="message"></param>
    public BytecodeVerificationException(BytecodeOffset offset, string message) :
        base($"{message} (offset {offset})")
    {

    }

}
