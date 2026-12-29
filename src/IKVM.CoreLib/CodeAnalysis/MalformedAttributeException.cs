using System;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// The exception table or an attribute of the code can't be decoded (JVMS 4.8). Java reports this as a ClassFormatError.
/// </summary>
sealed class MalformedAttributeException : Exception
{

    /// <summary>
    /// Initializes a new instance for an error that doesn't belong to a certain instruction.
    /// </summary>
    /// <param name="message"></param>
    public MalformedAttributeException(string message) :
        base(message)
    {

    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="offset">The bytecode offset that the malformed part describes.</param>
    /// <param name="message"></param>
    /// <param name="isOutdated">Whether the attribute can be read, but doesn't fit the code.</param>
    public MalformedAttributeException(BytecodeOffset offset, string message, bool isOutdated = false) :
        base($"{message} (offset {offset})")
    {
        IsOutdated = isOutdated;
    }

    /// <summary>
    /// Gets whether the attribute can be read, but doesn't fit the code. Tools that only change the code of a method leave such an attribute
    /// behind.
    /// </summary>
    public bool IsOutdated { get; }

}
