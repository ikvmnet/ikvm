using System;
using System.Linq;

namespace IKVM.CoreLib.Tests.Compiler2.JavaClasses;

/// <summary>
/// Bootstrap methods. The call sites that they return call the method of <see cref="Lib"/> with the name of the call site.
/// </summary>
public static class Bootstrap
{

    /// <summary>
    /// Creates the call site.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    static CallSite Link(string name, MethodType type) => new(type.DelegateType == null ? null : Delegate.CreateDelegate(type.DelegateType, typeof(Lib), name));

    /// <summary>
    /// Gets no additional argument.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public static CallSite plain(Lookup lookup, string name, MethodType type) => Link(name, type);

    /// <summary>
    /// Gets numbers of several types.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="third"></param>
    /// <returns></returns>
    public static CallSite numbers(Lookup lookup, string name, MethodType type, int first, long second, double third)
    {
        Lib.say($"{first} {second} {third}");
        return Link(name, type);
    }

    /// <summary>
    /// Gets a number of a type that contains all ints and longs, but not exactly.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="third"></param>
    /// <returns></returns>
    public static CallSite floats(Lookup lookup, string name, MethodType type, float first, float second, double third)
    {
        Lib.say($"{first} {second} {third}");
        return Link(name, type);
    }

    /// <summary>
    /// Gets values that no constant of the class file can be.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <param name="value"></param>
    /// <returns></returns>
    public static CallSite small(Lookup lookup, string name, MethodType type, bool value) => Link(name, type);

    /// <summary>
    /// Gets a byte.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <param name="value"></param>
    /// <returns></returns>
    public static CallSite small(Lookup lookup, string name, MethodType type, byte value) => Link(name, type);

    /// <summary>
    /// Gets a char.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <param name="value"></param>
    /// <returns></returns>
    public static CallSite small(Lookup lookup, string name, MethodType type, char value) => Link(name, type);

    /// <summary>
    /// Gets a number that no constant of the class file can be.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <param name="value"></param>
    /// <returns></returns>
    public static CallSite small(Lookup lookup, string name, MethodType type, short value) => Link(name, type);

    /// <summary>
    /// Gets a text and any number of other arguments.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <param name="text"></param>
    /// <param name="values"></param>
    /// <returns></returns>
    public static CallSite many(Lookup lookup, string name, MethodType type, string text, params object[] values)
    {
        Lib.say(string.Join(" ", new object[] { text }.Concat(values.Select(i => i is Integer number ? number.intValue() : i))));
        return Link(name, type);
    }

    /// <summary>
    /// Gets any number of texts.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <param name="values"></param>
    /// <returns></returns>
    public static CallSite texts(Lookup lookup, string name, MethodType type, params CharSequence[] values) => Link(name, type);

    /// <summary>
    /// Returns nothing.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    public static void nothing(Lookup lookup, string name, MethodType type)
    {

    }

    /// <summary>
    /// Returns a number.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public static int number(Lookup lookup, string name, MethodType type) => 0;

    /// <summary>
    /// Returns a text.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public static CharSequence text(Lookup lookup, string name, MethodType type) => default;

    /// <summary>
    /// Gets an array, but isn't declared with a variable number of arguments.
    /// </summary>
    /// <param name="lookup"></param>
    /// <param name="name"></param>
    /// <param name="type"></param>
    /// <param name="values"></param>
    /// <returns></returns>
    public static CallSite array(Lookup lookup, string name, MethodType type, object[] values) => Link(name, type);

    /// <summary>
    /// Gets everything in an array.
    /// </summary>
    /// <param name="values"></param>
    /// <returns></returns>
    public static CallSite all(params object[] values) => Link((string)values[1], (MethodType)values[2]);

}
