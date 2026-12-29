namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// Where the values in a local variable of the CIL come from.
/// </summary>
/// <remarks>
/// The first three are those of a <see cref="CilVariable"/>. The writer needs the others.
/// </remarks>
enum VariableOriginKind : byte
{

    /// <summary>
    /// The content of a local variable of the Java code.
    /// </summary>
    LocalVariable,

    /// <summary>
    /// The content of a local variable of the Java code while it has a name in the source, for a debugger.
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
    /// A value that isn't one of the Java code. It is only needed for a few instructions.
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
