namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// A value, and the CIL variable that it is in.
/// </summary>
/// <remarks>
/// The type state has one for each local variable, and a merge point has one for each local variable and for each value on the operand stack. Type
/// and variable stay together, so that whoever merges the types merges the variables, too.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
struct StoredValue<TJvmType>
    where TJvmType : notnull
{

    /// <summary>
    /// What is known about the value. If it is top, no instruction can use the value.
    /// </summary>
    public VerificationType<TJvmType> Type;

    /// <summary>
    /// The CIL variable, or <see cref="CilVariable.None"/> if the value needs none or nothing has arrived yet. A value on the operand stack is only
    /// in its variable if it can't stay on the evaluation stack.
    /// </summary>
    public CilVariable Variable;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="variable"></param>
    public StoredValue(in VerificationType<TJvmType> type, CilVariable variable)
    {
        Type = type;
        Variable = variable;
    }

    /// <inheritdoc />
    public override readonly string ToString() => Type.ToString();

}
