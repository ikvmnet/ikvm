namespace IKVM.CoreLib.Compiler2;

/// <summary>
/// How .NET code loads and stores a field.
/// </summary>
internal enum FieldAccessKind
{

    /// <summary>
    /// Directly, with an instruction such as ldfld, or as a constant. If the field is static and belongs to another class, that class is initialized
    /// first. The object of a value type is unboxed before.
    /// </summary>
    Instruction,

    /// <summary>
    /// With an instruction for a volatile field. There is a memory barrier before a load and after a store.
    /// </summary>
    VolatileInstruction,

    /// <summary>
    /// By calling a method.
    /// </summary>
    Method,

}
