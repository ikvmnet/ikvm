using System;
using System.Linq;
using System.Reflection;

using FluentAssertions;

using IKVM.Java.Tests.Util;

namespace IKVM.Tests.Runtime;

/// <summary>
/// A Java class for tests of lambdas and method references, compiled when the test runs. Each of its cases is a public
/// static method with a boolean parameter. It returns its lambda or method reference when that is false, so that the class
/// that implements it can be checked before it is called, and the result of calling it when that is true.
/// </summary>
sealed class LambdaTestClass
{

    /// <summary>
    /// The compiled class.
    /// </summary>
    readonly Type type;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="name">The name of the class.</param>
    /// <param name="source">The source of the class.</param>
    /// <param name="others">Other classes that the compiler needs to know.</param>
    public LambdaTestClass(string name, string source, params InMemoryCodeUnit[] others)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(name, source), .. others]);
        compiler.Compile();
        type = global::ikvm.runtime.Util.getRuntimeTypeFromClass(compiler.GetClass(name));
    }

    /// <summary>
    /// Checks the class that implements the lambda or method reference of the given case, and returns the result of
    /// calling it as Java writes it.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    public string Run(string name)
    {
        var methods = Invoke(name, false).GetType().GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance);
        var errors = methods.SelectMany(ILVerifier.Verify);
        errors.Should().BeEmpty();

        return global::java.lang.String.valueOf(Invoke(name, true));
    }

    /// <summary>
    /// Calls the method of the given case.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="run"></param>
    /// <returns></returns>
    object Invoke(string name, bool run)
    {
        try
        {
            return type.GetMethod(name).Invoke(null, [run]);
        }
        catch (TargetInvocationException e)
        {
            throw e.InnerException;
        }
    }

}
