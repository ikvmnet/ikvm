using System.Collections.Generic;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// The types, fields, methods and constants of a program that doesn't exist, as rows of tables. Everybody else only has the numbers of the rows.
/// </summary>
sealed class FakeTables
{

    /// <summary>
    /// The types by their number. The first row is empty: the number 0 stands for no type.
    /// </summary>
    readonly List<FakeTypeRow> _types = [default];

    /// <summary>
    /// The fields and methods by their number. The first row is empty: the number 0 stands for none.
    /// </summary>
    readonly List<FakeMemberRow> _members = [default];

    /// <summary>
    /// The constants by their index. No constant has the index 0 (JVMS 4.1).
    /// </summary>
    readonly List<FakeConstantRow> _constants = [default];

    /// <summary>
    /// Initializes a new instance with the types that every program has.
    /// </summary>
    public FakeTables()
    {
        Void = AddType(new("void", JvmTypeKind.Void));
        Boolean = AddType(new("boolean", JvmTypeKind.Boolean));
        Byte = AddType(new("byte", JvmTypeKind.Byte));
        Char = AddType(new("char", JvmTypeKind.Char));
        Short = AddType(new("short", JvmTypeKind.Short));
        Int = AddType(new("int", JvmTypeKind.Int));
        Long = AddType(new("long", JvmTypeKind.Long));
        Float = AddType(new("float", JvmTypeKind.Float));
        Double = AddType(new("double", JvmTypeKind.Double));
        Object = AddType(new("java.lang.Object", JvmTypeKind.Object));
        Throwable = AddClass("java.lang.Throwable");
        CurrentClass = AddClass("Current");
    }

    #region Types

    /// <summary>
    /// Gets the type void.
    /// </summary>
    public FakeType Void { get; }

    /// <summary>
    /// Gets the type boolean.
    /// </summary>
    public FakeType Boolean { get; }

    /// <summary>
    /// Gets the type byte.
    /// </summary>
    public FakeType Byte { get; }

    /// <summary>
    /// Gets the type char.
    /// </summary>
    public FakeType Char { get; }

    /// <summary>
    /// Gets the type short.
    /// </summary>
    public FakeType Short { get; }

    /// <summary>
    /// Gets the type int.
    /// </summary>
    public FakeType Int { get; }

    /// <summary>
    /// Gets the type long.
    /// </summary>
    public FakeType Long { get; }

    /// <summary>
    /// Gets the type float.
    /// </summary>
    public FakeType Float { get; }

    /// <summary>
    /// Gets the type double.
    /// </summary>
    public FakeType Double { get; }

    /// <summary>
    /// Gets the type java.lang.Object.
    /// </summary>
    public FakeType Object { get; }

    /// <summary>
    /// Gets the type java.lang.Throwable.
    /// </summary>
    public FakeType Throwable { get; }

    /// <summary>
    /// Gets the class whose methods are looked at.
    /// </summary>
    public FakeType CurrentClass { get; }

    /// <summary>
    /// Gets what is known about a type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public FakeTypeRow this[FakeType type] => _types[type.Row];

    /// <summary>
    /// Adds a class.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="superclass">The superclass. Without one it is java.lang.Object.</param>
    /// <returns></returns>
    public FakeType AddClass(string name, FakeType superclass = default) => AddType(new(name, JvmTypeKind.Object, superclass == default ? Object : superclass));

    /// <summary>
    /// Adds a class that the current one can't use, because it is in another package.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="superclass">The superclass. Without one it is java.lang.Object.</param>
    /// <returns></returns>
    public FakeType AddHiddenClass(string name, FakeType superclass = default) => AddType(new(name, JvmTypeKind.Object, superclass == default ? Object : superclass, IsHidden: true));

    /// <summary>
    /// Adds a class that can't be loaded.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    public FakeType AddUnloadableClass(string name) => AddType(new(name, JvmTypeKind.Object, IsUnloadable: true));

    /// <summary>
    /// Adds the type of the arrays with components of a type.
    /// </summary>
    /// <param name="componentType"></param>
    /// <returns></returns>
    public FakeType AddArray(FakeType componentType) => AddType(new($"[{GetDescriptor(componentType)}", JvmTypeKind.Object, Object, componentType));

    /// <summary>
    /// Gets the descriptor of a class or an array, with dots.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public string GetDescriptor(FakeType type) => this[type].ComponentType != default ? this[type].Name : $"L{this[type].Name};";

    /// <summary>
    /// Adds a row to the table of types.
    /// </summary>
    /// <param name="row"></param>
    /// <returns></returns>
    FakeType AddType(FakeTypeRow row)
    {
        _types.Add(row);
        return new(_types.Count - 1);
    }

    #endregion

    #region Members

    /// <summary>
    /// Gets what is known about a field.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    public FakeMemberRow this[FakeField field] => _members[field.Row];

    /// <summary>
    /// Gets what is known about a method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    public FakeMemberRow this[FakeMethod method] => _members[method.Row];

    #endregion

    #region Constants

    /// <summary>
    /// Gets or sets the constant that names $assertionsDisabled, or nil if the class is compiled with its assertions.
    /// </summary>
    public FieldrefConstantHandle AssertionStatusConstant { get; set; }

    /// <summary>
    /// Gets a constant by its index.
    /// </summary>
    /// <param name="index"></param>
    /// <returns>Nil if there is none.</returns>
    public ConstantHandle GetConstant(int index) => index > 0 && index < _constants.Count ? new(_constants[index].Kind, (ushort)index) : default;

    /// <summary>
    /// Gets what is known about a constant.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    public FakeConstantRow this[ConstantHandle constant] => _constants[constant.Slot];

    /// <summary>
    /// Gets the row of the field or the method that a constant names.
    /// </summary>
    /// <param name="constant"></param>
    /// <returns></returns>
    public FakeMemberRow GetMember(ConstantHandle constant) => _members[this[constant].Member];

    /// <summary>
    /// Adds a constant that names a class.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public ClassConstantHandle AddClassConstant(FakeType type) => (ClassConstantHandle)AddConstant(new(ConstantKind.Class, type));

    /// <summary>
    /// Adds a field and a constant that names it.
    /// </summary>
    /// <param name="declaringType"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <returns>The constant.</returns>
    public FieldrefConstantHandle AddField(FakeType declaringType, string name, FakeType type) => (FieldrefConstantHandle)AddMember(ConstantKind.Fieldref, new(declaringType, name, type));

    /// <summary>
    /// Adds a dynamic constant.
    /// </summary>
    /// <param name="type">The type of its value.</param>
    /// <returns>The constant.</returns>
    public DynamicConstantHandle AddDynamicConstant(FakeType type) => (DynamicConstantHandle)AddMember(ConstantKind.Dynamic, new(default, "_", type));

    /// <summary>
    /// Adds a method and a constant that names it.
    /// </summary>
    /// <param name="declaringType"></param>
    /// <param name="name"></param>
    /// <param name="returnType"></param>
    /// <param name="parameterTypes"></param>
    /// <returns>The constant.</returns>
    public MethodrefConstantHandle AddMethod(FakeType declaringType, string name, FakeType returnType, params FakeType[] parameterTypes) => (MethodrefConstantHandle)AddMember(ConstantKind.Methodref, new(declaringType, name, returnType, parameterTypes));

    /// <summary>
    /// Adds a field or a method and a constant that names it.
    /// </summary>
    /// <param name="kind"></param>
    /// <param name="row"></param>
    /// <returns>The constant.</returns>
    ConstantHandle AddMember(ConstantKind kind, FakeMemberRow row)
    {
        _members.Add(row);
        return AddConstant(new(kind, row.DeclaringType, _members.Count - 1));
    }

    /// <summary>
    /// Adds a row to the table of constants.
    /// </summary>
    /// <param name="row"></param>
    /// <returns>The constant.</returns>
    ConstantHandle AddConstant(FakeConstantRow row)
    {
        _constants.Add(row);
        return new(row.Kind, (ushort)(_constants.Count - 1));
    }

    #endregion

}
