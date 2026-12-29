using System.Diagnostics.CodeAnalysis;

namespace IKVM.CoreLib.CodeAnalysis;

/// <summary>
/// What <see cref="VerificationTypeSystem{TContext, TJvmType}"/> asks: what a type is, and how it relates to others.
/// </summary>
/// <remarks>
/// <para>
/// A class that can't be loaded has a type like every other one. Only its name is known, so nothing else but <see cref="GetKind"/>,
/// <see cref="IsPrimitive"/>, <see cref="IsSameType"/>, <see cref="GetName"/>, <see cref="GetDescriptor"/> and <see cref="IsUnloadable"/> is asked about
/// it, and whether another class names it as its interface (<see cref="NamesInterface"/>).
/// </para>
/// <para>
/// See <see cref="IBytecodeDecoderContext{TJvmClassMethod}"/> for how to implement a context.
/// </para>
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
interface IVerificationTypeSystemContext<TJvmType>
    where TJvmType : notnull
{

    #region Well-known types

    /// <summary>
    /// Gets the class that is being compiled.
    /// </summary>
    TJvmType CurrentClass { get; }

    /// <summary>
    /// Gets the type java.lang.Object.
    /// </summary>
    TJvmType TypeOfJavaLangObject { get; }

    /// <summary>
    /// Gets the type java.lang.Throwable.
    /// </summary>
    TJvmType TypeOfJavaLangThrowable { get; }

    /// <summary>
    /// Gets the type boolean.
    /// </summary>
    TJvmType TypeOfBoolean { get; }

    /// <summary>
    /// Gets the type byte.
    /// </summary>
    TJvmType TypeOfByte { get; }

    /// <summary>
    /// Gets the type char.
    /// </summary>
    TJvmType TypeOfChar { get; }

    /// <summary>
    /// Gets the type short.
    /// </summary>
    TJvmType TypeOfShort { get; }

    /// <summary>
    /// Gets the type int.
    /// </summary>
    TJvmType TypeOfInt { get; }

    /// <summary>
    /// Gets the type long.
    /// </summary>
    TJvmType TypeOfLong { get; }

    /// <summary>
    /// Gets the type float.
    /// </summary>
    TJvmType TypeOfFloat { get; }

    /// <summary>
    /// Gets the type double.
    /// </summary>
    TJvmType TypeOfDouble { get; }

    #endregion

    #region Types

    /// <summary>
    /// Gets whether there is no type, because the value is the default of <typeparamref name="TJvmType"/>.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsNil([NotNullWhen(false)] TJvmType? type);

    /// <summary>
    /// Gets the kind of a type.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    JvmTypeKind GetKind(TJvmType type);

    /// <summary>
    /// Gets whether two types are the same. Each time a class that can't be loaded is looked up there can be a new type for it.
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <returns></returns>
    bool IsSameType(TJvmType first, TJvmType second);

    /// <summary>
    /// Gets the name of a type, such as java.lang.String. An array has its descriptor as its name.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    string GetName(TJvmType type);

    /// <summary>
    /// Gets the descriptor of a type (JVMS 4.3.2) with dots instead of slashes, such as Ljava.lang.String;.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    string GetDescriptor(TJvmType type);

    /// <summary>
    /// Gets whether a class can't be loaded, or an array has components of such a class.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsUnloadable(TJvmType type);

    /// <summary>
    /// Gets whether a type is a primitive type or void.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsPrimitive(TJvmType type);

    /// <summary>
    /// Gets whether a type is an interface.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsInterface(TJvmType type);

    /// <summary>
    /// Gets whether a type is a value type of .NET that Java code sees as a class. Neither the primitive types nor the ghost interfaces belong to
    /// them.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool IsNonPrimitiveValueType(TJvmType type);

    #endregion

    #region Classes

    /// <summary>
    /// Gets the superclass of a class.
    /// </summary>
    /// <param name="type"></param>
    /// <returns>Nil if there is none: for java.lang.Object and for an interface.</returns>
    TJvmType? GetBaseType(TJvmType type);

    /// <summary>
    /// Gets whether one of the superclasses of a class can't be loaded, although the class itself is there. Only ikvmc can come across that: both
    /// are in assemblies, and it hasn't been told about the one with the superclass.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    bool HasUnloadableBaseType(TJvmType type);

    /// <summary>
    /// Gets whether a type is a subclass or a subinterface of another one, or the same.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="baseType"></param>
    /// <returns></returns>
    bool IsSubTypeOf(TJvmType type, TJvmType baseType);

    /// <summary>
    /// Gets whether a class or an interface has an interface, directly or through another type.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="interfaceType"></param>
    /// <returns></returns>
    bool ImplementsInterface(TJvmType type, TJvmType interfaceType);

    /// <summary>
    /// Gets whether a class or an interface names an interface itself as one of its superinterfaces.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="interfaceType"></param>
    /// <returns></returns>
    bool NamesInterface(TJvmType type, TJvmType interfaceType);

    /// <summary>
    /// Gets whether every object of a type is certain to be one of another type, with the superclasses and interfaces that the type has in Java.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="target"></param>
    /// <returns></returns>
    bool IsAssignableTo(TJvmType type, TJvmType target);

    /// <summary>
    /// Gets whether the code of a class can use a type (JVMS 5.4.4).
    /// </summary>
    /// <param name="type"></param>
    /// <param name="caller"></param>
    /// <returns></returns>
    bool IsAccessibleFrom(TJvmType type, TJvmType caller);

    /// <summary>
    /// Gets the type that takes the place of one that isn't public, where that can't be used: its nearest public superclass, or java.lang.Object for
    /// an interface.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    TJvmType GetPublicBaseType(TJvmType type);

    #endregion

    #region Arrays

    /// <summary>
    /// Gets the type of the components of an array.
    /// </summary>
    /// <param name="arrayType"></param>
    /// <returns></returns>
    TJvmType GetComponentType(TJvmType arrayType);

    /// <summary>
    /// Gets the type of the arrays whose components have a type.
    /// </summary>
    /// <param name="componentType"></param>
    /// <returns></returns>
    TJvmType MakeArrayType(TJvmType componentType);

    /// <summary>
    /// Creates the type of a class that can't be loaded, or of an array of it.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    TJvmType CreateUnloadableType(string name);

    #endregion

}
