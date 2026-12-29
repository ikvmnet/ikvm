using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace IKVM.Tests.Runtime;

/// <summary>
/// A .NET type for the tests of the compiler. It is only what ILASM writes for the type, so two are equal if ILASM
/// writes the same for them.
/// </summary>
sealed record FakeClrType
{

    /// <summary>
    /// The types that ILASM writes as keywords.
    /// </summary>
    public static readonly Dictionary<string, string> Keywords = new()
    {
        ["System.Void"] = "void",
        ["System.Boolean"] = "bool",
        ["System.Char"] = "char",
        ["System.SByte"] = "int8",
        ["System.Byte"] = "uint8",
        ["System.Int16"] = "int16",
        ["System.UInt16"] = "uint16",
        ["System.Int32"] = "int32",
        ["System.UInt32"] = "uint32",
        ["System.Int64"] = "int64",
        ["System.UInt64"] = "uint64",
        ["System.Single"] = "float32",
        ["System.Double"] = "float64",
        ["System.IntPtr"] = "native int",
        ["System.UIntPtr"] = "native uint",
        ["System.Object"] = "object",
        ["System.String"] = "string",
    };

    /// <summary>
    /// The type parameter of a generic method that has one.
    /// </summary>
    public static readonly FakeClrType MethodParameter = new("!!0");

    /// <summary>
    /// Gets a type that ILASM writes as a keyword.
    /// </summary>
    public static FakeClrType BuiltIn(string name) => new(Keywords[name], Keywords[name], name);

    /// <summary>
    /// Gets a class. The name of a nested one follows that of its declaring type after a slash.
    /// </summary>
    public static FakeClrType Class(string name) => new("class " + name, name, name);

    /// <summary>
    /// Gets a value type. The name of a nested one follows that of its declaring type after a slash.
    /// </summary>
    public static FakeClrType ValueType(string name) => new("valuetype " + name, name, name);

    /// <summary>
    /// Formats the name of a member as ILASM does: in quotes, unless it is an identifier or that of a constructor.
    /// </summary>
    public static string FormatName(string name)
    {
        return name is ".ctor" or ".cctor" || Regex.IsMatch(name, @"^[A-Za-z_$@`?][A-Za-z0-9_$@`?]*$") ? name : "'" + name + "'";
    }

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="signature">The type in a signature.</param>
    /// <param name="operand">The type as an operand.</param>
    /// <param name="owner">The type before the name of its member.</param>
    FakeClrType(string signature, string operand, string owner)
    {
        Signature = signature;
        Operand = operand;
        Owner = owner;
    }

    /// <summary>
    /// Initializes a new instance whose text is the same wherever ILASM writes the type.
    /// </summary>
    FakeClrType(string text) :
        this(text, text, text)
    {

    }

    /// <summary>
    /// Gets the type in a signature, such as <c>int32</c> or <c>class java.lang.Class</c>.
    /// </summary>
    public string Signature { get; }

    /// <summary>
    /// Gets the type as an operand, such as <c>int32</c> or <c>java.lang.Class</c>.
    /// </summary>
    public string Operand { get; }

    /// <summary>
    /// Gets the type before the name of its member, such as <c>System.Int32</c> or <c>java.lang.Class</c>.
    /// </summary>
    public string Owner { get; }

    /// <summary>
    /// Gets the type of one-dimensional arrays of this type.
    /// </summary>
    public FakeClrType MakeArrayType() => new(Signature + "[]");

    /// <summary>
    /// Gets the type of managed pointers to this type.
    /// </summary>
    public FakeClrType MakeByRefType() => new(Signature + "&");

    /// <summary>
    /// Gets the instantiation of this type, a generic one with one type parameter, with <paramref name="argument"/>.
    /// </summary>
    public FakeClrType MakeGenericType(FakeClrType argument) => new(Signature + "<" + argument + ">");

    /// <inheritdoc />
    public override string ToString() => Signature;

}
