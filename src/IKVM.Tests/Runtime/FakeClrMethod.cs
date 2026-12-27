namespace IKVM.Tests.Runtime;

/// <summary>
/// A .NET method for the tests of the compiler. Like <see cref="FakeClrType"/>, it is only what ILASM writes for it.
/// </summary>
sealed record FakeClrMethod
{

    /// <summary>
    /// Gets a static method.
    /// </summary>
    public static FakeClrMethod Static(FakeClrType returnType, FakeClrType declaringType, string name, params FakeClrType[] parameterTypes) => new(true, returnType, declaringType, name, parameterTypes);

    /// <summary>
    /// Gets an instance method or a constructor.
    /// </summary>
    public static FakeClrMethod Instance(FakeClrType returnType, FakeClrType declaringType, string name, params FakeClrType[] parameterTypes) => new(false, returnType, declaringType, name, parameterTypes);

    readonly string _member;
    readonly string _typeArguments;
    readonly string _parameters;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    FakeClrMethod(bool isStatic, FakeClrType returnType, FakeClrType declaringType, string name, FakeClrType[] parameterTypes)
    {
        IsStatic = isStatic;
        _member = returnType + " " + declaringType.Owner + "::" + FakeClrType.FormatName(name);
        _typeArguments = "";
        _parameters = "(" + string.Join<FakeClrType>(", ", parameterTypes) + ")";
    }

    /// <summary>
    /// Initializes the instantiation of <paramref name="definition"/>, a generic method with one type parameter.
    /// </summary>
    FakeClrMethod(FakeClrMethod definition, FakeClrType typeArgument)
    {
        IsStatic = definition.IsStatic;
        _member = definition._member;
        _typeArguments = "<" + typeArgument + ">";
        _parameters = definition._parameters;
    }

    /// <summary>
    /// Gets whether the method is static.
    /// </summary>
    public bool IsStatic { get; }

    /// <summary>
    /// Gets the instantiation of a generic method, which ILASM writes with the signature of its definition.
    /// </summary>
    public FakeClrMethod MakeGenericMethod(FakeClrType typeArgument) => new(this, typeArgument);

    /// <inheritdoc />
    public override string ToString() => (IsStatic ? "" : "instance ") + _member + _typeArguments + _parameters;

}
