using System;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// A ghost interface: in signatures it is a value type that holds the object, because a .NET class that Java sees as an implementation of it
/// doesn't really implement anything.
/// </summary>
public struct CharSequence
{

    /// <summary>
    /// The object.
    /// </summary>
    public object __ref;

    /// <summary>
    /// Gets the number of characters.
    /// </summary>
    /// <returns></returns>
    public int length() => ((string)__ref).Length;

    /// <summary>
    /// Gets whether an object implements the interface.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static bool IsInstance(object value) => value is string;

    /// <summary>
    /// Gets the object that a value holds.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static object GetObject(CharSequence value) => value.__ref;

    /// <summary>
    /// Casts an object to the interface.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static CharSequence Cast(object? value) => value is null or string ? new() { __ref = value! } : throw new InvalidCastException();

}
