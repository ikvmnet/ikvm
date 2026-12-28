using System;
using System.Collections.Generic;
using System.Reflection;

using IKVM.CoreLib.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// A method that has been compiled. It can be called.
/// </summary>
/// <param name="Method">The .NET method. An instance method is a static one that gets the object as its first argument.</param>
/// <param name="Cil">The listing of its instructions.</param>
/// <param name="Locals">The types of its local variables.</param>
/// <param name="Stubs">The listings of the methods that the compiler has added to the class for it.</param>
/// <param name="Warnings">What the user of ikvmc gets to read.</param>
/// <param name="Error">What is wrong with the Java code, or <c>null</c> if it is correct.</param>
sealed record class CompiledMethod(MethodInfo Method, IReadOnlyList<string> Cil, IReadOnlyList<string> Locals, IReadOnlyDictionary<string, string[]> Stubs, IReadOnlyList<string> Warnings, LinkingException? Error)
{

    /// <summary>
    /// Creates a delegate that calls the method.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public T CreateDelegate<T>() where T : Delegate => (T)Method.CreateDelegate(typeof(T));

}
