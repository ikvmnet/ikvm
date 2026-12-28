namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// A local variable that already holds the object when its constructor is called. Afterwards it holds an initialized object.
/// </summary>
/// <param name="ConstructorCall">The index of the instruction that calls the constructor.</param>
/// <param name="LocalIndex"></param>
/// <param name="Type">The type of the object afterwards.</param>
/// <param name="IsThis">Whether a constructor has called another one for its own object.</param>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly record struct InitializedLocal<TJvmType>(int ConstructorCall, int LocalIndex, VerificationType<TJvmType> Type, bool IsThis)
    where TJvmType : notnull;
