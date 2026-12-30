namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What is known about a value in a local variable or on the operand stack: its kind, and for an object its class (JVMS 4.10.1.2).
/// </summary>
/// <remarks>
/// The kind stands next to the type, because almost every instruction asks for it. Two of these can't be compared with an operator, because it
/// takes the context to say whether two classes are the same: see <see cref="VerificationTypeSystem{TContext, TJvmType}.IsSame"/>. The type
/// with the same name in IKVM.CoreLib.Verification belongs to MethodVerifier, which the first compiler uses.
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
readonly struct VerificationType<TJvmType>
    where TJvmType : notnull
{

    /// <summary>
    /// The kind of the value.
    /// </summary>
    public readonly JvmTypeKind Kind;

    /// <summary>
    /// Whether an object may be of another class than <see cref="Type"/>, because the analyzer has only been told that it has this one. The JVM
    /// specification treats interfaces like Object (JVMS 4.10.1.2), a class that can't be loaded can't be compared with another one, and
    /// Unsafe.defineAnonymousClass can put any object in the place of a string constant.
    /// </summary>
    public readonly bool IsUnchecked;

    /// <summary>
    /// For an uninitialized object the index of the instruction new that has created it, for a return address that of the instruction to go
    /// on with. 0 for all others.
    /// </summary>
    public readonly int Instruction;

    /// <summary>
    /// The type of the object or of the number. For null, <see cref="Top"/>, an uninitialized object and a return address there is none, so it means
    /// nothing.
    /// </summary>
    public readonly TJvmType Type;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="kind"></param>
    /// <param name="type"></param>
    /// <param name="instruction"></param>
    /// <param name="isUnchecked"></param>
    public VerificationType(JvmTypeKind kind, TJvmType type, int instruction = 0, bool isUnchecked = false)
    {
        Kind = kind;
        Type = type;
        Instruction = instruction;
        IsUnchecked = isUnchecked;
    }

    /// <summary>
    /// Gets the type of a value that no instruction can use. This is the default.
    /// </summary>
    public static VerificationType<TJvmType> Top => default;

    /// <summary>
    /// Gets whether no instruction can use the value.
    /// </summary>
    public bool IsTop => Kind == JvmTypeKind.Top;

    /// <summary>
    /// Gets whether the value is an int for the instructions of the JVM: it is one, or a boolean, byte, char or short (JVMS 2.11.1).
    /// </summary>
    public bool IsInt => Kind is >= JvmTypeKind.Int and <= JvmTypeKind.Short;

    /// <summary>
    /// Gets whether the value is an object whose constructor has been executed, and not null.
    /// </summary>
    public bool IsObject => Kind == JvmTypeKind.Object;

    /// <summary>
    /// Gets whether the value is an object whose constructor has been executed, or null.
    /// </summary>
    public bool IsObjectOrNull => Kind is JvmTypeKind.Object or JvmTypeKind.Null;

    /// <summary>
    /// Gets whether the value is a reference, also one to an object whose constructor has not been executed yet.
    /// </summary>
    public bool IsReference => Kind is >= JvmTypeKind.Null and <= JvmTypeKind.UninitializedThis;

    /// <summary>
    /// Gets whether the value is a reference to an object whose constructor has not been executed yet.
    /// </summary>
    public bool IsUninitialized => Kind is JvmTypeKind.Uninitialized or JvmTypeKind.UninitializedThis;

    /// <summary>
    /// Gets whether the value is a long or a double. The JVM specification calls these types category 2 (JVMS 2.11.1).
    /// </summary>
    public bool IsCategory2 => Kind is JvmTypeKind.Long or JvmTypeKind.Double;

    /// <summary>
    /// Gets how many local variables the value takes, and how much it adds to the depth of the operand stack (JVMS 2.6.1 and 2.6.2).
    /// </summary>
    public int Size => IsCategory2 ? 2 : 1;

    /// <summary>
    /// Gets whether a value that is on the operand stack is also on the evaluation stack of .NET. An instruction new pushes nothing there,
    /// because .NET creates the object only when the constructor is called, and there are no return addresses. Values that can't be used
    /// aren't there either.
    /// </summary>
    public bool IsOnEvaluationStack => Kind is not (JvmTypeKind.Top or JvmTypeKind.Uninitialized or JvmTypeKind.ReturnAddress);

    /// <summary>
    /// Gets whether a value has to be stored in a CIL variable to keep it. In contrast to the others, "this" can always be loaded from the
    /// argument as long as no other constructor has been called.
    /// </summary>
    public bool IsStoredInVariable => Kind is >= JvmTypeKind.Int and <= JvmTypeKind.Object;

    /// <summary>
    /// Gets the same type for an object that may be of another class.
    /// </summary>
    /// <returns></returns>
    public VerificationType<TJvmType> AsUnchecked() => new(Kind, Type, Instruction, isUnchecked: true);

    /// <inheritdoc />
    public override string ToString() => Kind switch
    {
        JvmTypeKind.Top => "top",
        JvmTypeKind.Null => "null",
        JvmTypeKind.UninitializedThis => "uninitializedThis",
        JvmTypeKind.Uninitialized or JvmTypeKind.ReturnAddress => $"{Kind.ToString().ToLowerInvariant()}({Instruction})",
        _ => Type.ToString() ?? "",
    };

}
