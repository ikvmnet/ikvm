namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What the values of a <see cref="CilVariable"/> are in the Java code.
/// </summary>
enum VariableOriginKind : byte
{

    /// <summary>
    /// The content of a local variable.
    /// </summary>
    LocalVariable,

    /// <summary>
    /// The content of a local variable while it has a name in the source, for a debugger.
    /// </summary>
    NamedLocalVariable,

    /// <summary>
    /// A value on the operand stack that can't stay on the evaluation stack of .NET.
    /// </summary>
    OperandStack,

    /// <summary>
    /// One of two numbers that an instruction such as lcmp compares.
    /// </summary>
    ComparedNumber,

    /// <summary>
    /// A value that the Java code doesn't know, and that is only needed for a few instructions.
    /// </summary>
    Temporary,

    /// <summary>
    /// An argument of invokedynamic.
    /// </summary>
    CallSiteArgument,

    /// <summary>
    /// The result of the method.
    /// </summary>
    ReturnValue,

    /// <summary>
    /// The java.lang.Class that a static synchronized method has locked.
    /// </summary>
    LockedClass,

}
