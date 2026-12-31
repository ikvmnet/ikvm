using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests that several threads can be the first to use the classes of two class loaders, one of which uses the other.
/// </summary>
/// <remarks>
/// Each class loader has a dynamic module of its own with a lock of its own. A thread that compiles a class of the application needs the locks of both modules, while
/// others compile classes of the library.
/// </remarks>
[TestClass]
public class ConcurrentClassLoadersTests
{

    /// <summary>
    /// The number of times that new class loaders are used. If the threads can wait for each other forever, they do in one of the first few.
    /// </summary>
    const int Rounds = 10;

    /// <summary>
    /// The number of classes in each class loader.
    /// </summary>
    const int Classes = 12;

    /// <summary>
    /// The number of methods in each class.
    /// </summary>
    const int Methods = 20;

    /// <summary>
    /// Types for the parameters of the methods. Each method has two of them, so that .NET has to add many types to the modules.
    /// </summary>
    static readonly string[] types = ["String", "java.util.List", "java.util.Map", "Thread", "java.io.File", "java.net.URL", "java.util.Date", "Class", "int[]", "Object"];

    /// <summary>
    /// Compiles classes.
    /// </summary>
    /// <param name="units">The source code.</param>
    /// <returns>The compiled classes.</returns>
    static InMemoryCompiler Compile(IEnumerable<InMemoryCodeUnit> units)
    {
        var compiler = new InMemoryCompiler(units.ToArray());
        compiler.Compile();
        return compiler;
    }

    /// <summary>
    /// Lets four threads take turns in using the classes of a library and an application for the first time, each time with new class loaders.
    /// </summary>
    /// <param name="compiler">The classes <c>application.Application0</c>, <c>library.Library0</c> and so on, each with a method <c>use</c>.</param>
    /// <returns>For each round, what the methods have returned. The classes of the application and of the library take turns.</returns>
    static IEnumerable<object[]> UseClasses(InMemoryCompiler compiler)
    {
        for (int round = 0; round < Rounds; round++)
        {
            var library = new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), compiler, "library.");
            var application = new CompiledClassLoader(library, compiler, "application.");
            var classes = Enumerable.Range(0, Classes)
                .SelectMany(i => new[] { application.loadClass("application.Application" + i), library.loadClass("library.Library" + i) })
                .ToArray();

            var next = -1;
            var results = new object[classes.Length];

            void Use()
            {
                for (int i; (i = Interlocked.Increment(ref next)) < classes.Length;)
                    results[i] = classes[i].getMethod("use").invoke(null);
            }

            ConcurrentCompilationTests.RunTogether(Use, Use, Use, Use);
            yield return results;
        }
    }

    /// <summary>
    /// The classes of the library call each other, and those of the application call the library.
    /// </summary>
    [TestMethod]
    public void CanUseClassesOfTwoClassLoadersForTheFirstTime()
    {
        // the two types depend on the class and on the method, so that no two methods have the same signature
        static string First(int type, int method) => types[(type + method) % types.Length];
        static string Second(int type, int method) => types[(type + method * 3) % types.Length];

        // every class calls the methods of three classes of the library
        static string Calls(int type) => string.Join(" + ",
            from method in Enumerable.Range(0, Methods)
            from other in Enumerable.Range(type + 1, 3).Select(i => i % Classes)
            select $"library.Library{other}.method{method}(({First(other, method)}) null, ({Second(other, method)}) null)");

        var units = new List<InMemoryCodeUnit>();
        for (int type = 0; type < Classes; type++)
        {
            var methods = string.Join(" ", Enumerable.Range(0, Methods).Select(method => $"public static int method{method}({First(type, method)} a, {Second(type, method)} b) {{ return {method}; }}"));
            units.Add(new($"library.Library{type}", $"package library; public class Library{type} {{ {methods} public static int use() {{ return {Calls(type)}; }} }}"));
            units.Add(new($"application.Application{type}", $"package application; public class Application{type} {{ public static int use() {{ return {Calls(type)}; }} }}"));
        }

        // each method returns its number, and each class adds up what it gets from three classes
        foreach (var results in UseClasses(Compile(units)))
            results.Should().Equal(Enumerable.Repeat<object>(java.lang.Integer.valueOf(3 * Methods * (Methods - 1) / 2), results.Length));
    }

    /// <summary>
    /// Both have lambdas for the interfaces of the library. .NET needs the interface to create the class of a lambda, so a thread that compiles a class of the application
    /// also finishes one of the library.
    /// </summary>
    [TestMethod]
    public void CanUseLambdasForInterfacesOfAnotherClassLoader()
    {
        var units = new List<InMemoryCodeUnit>();
        for (int type = 0; type < Classes; type++)
        {
            var use = $"{{ library.Function{type} function = x -> x + {type}; return function.twice(1); }}";
            units.Add(new($"library.Function{type}", $"package library; public interface Function{type} {{ int apply(int x); default int twice(int x) {{ return apply(apply(x)); }} }}"));
            units.Add(new($"library.Library{type}", $"package library; public class Library{type} {{ public static int use() {use} }}"));
            units.Add(new($"application.Application{type}", $"package application; public class Application{type} {{ public static int use() {use} }}"));
        }

        // each lambda adds the number of its class, and is called twice
        foreach (var results in UseClasses(Compile(units)))
            results.Should().Equal(Enumerable.Range(0, results.Length).Select(i => (object)java.lang.Integer.valueOf(1 + i / 2 * 2)));
    }

    /// <summary>
    /// The application calls <c>MethodHandle.invoke</c> with an interface of the library in the signature. .NET needs all types in the signature for the cache of the call,
    /// while other threads finish the same interface because a class of the library implements it.
    /// </summary>
    [TestMethod]
    public void CanInvokeMethodHandlesWithTypesOfAnotherClassLoader()
    {
        var units = new List<InMemoryCodeUnit>();
        for (int type = 0; type < Classes; type++)
        {
            var shape = $"library.Shape{type}";
            units.Add(new(shape, $"package library; public interface Shape{type} {{ int size(); default int twice() {{ return 2 * size(); }} }}"));
            units.Add(new($"library.Library{type}", $"package library; public class Library{type} implements Shape{type} {{ public int size() {{ return {type}; }} public static int use() {{ return new Library{type}().twice(); }} }}"));
            units.Add(new($"application.Application{type}", $$"""
                package application;

                import java.lang.invoke.*;

                public class Application{{type}} {

                    static int call({{shape}} shape) { return {{2 * type}}; }

                    public static int use() throws Throwable {
                        MethodHandle handle = MethodHandles.lookup().findStatic(Application{{type}}.class, "call", MethodType.methodType(int.class, {{shape}}.class));
                        return (int)handle.invoke(({{shape}})null);
                    }

                }
                """));
        }

        // both return twice the number of the class
        foreach (var results in UseClasses(Compile(units)))
            results.Should().Equal(Enumerable.Range(0, results.Length).Select(i => (object)java.lang.Integer.valueOf(i / 2 * 2)));
    }

}
