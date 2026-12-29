namespace IKVM.Tests.Runtime;

/// <summary>
/// A .NET field for the tests of the compiler. Like <see cref="FakeClrType"/>, it is only what ILASM writes for it.
/// </summary>
sealed record FakeClrField
{

    readonly string _text;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public FakeClrField(FakeClrType fieldType, FakeClrType declaringType, string name)
    {
        _text = fieldType + " " + declaringType.Owner + "::" + FakeClrType.FormatName(name);
    }

    /// <inheritdoc />
    public override string ToString() => _text;

}
