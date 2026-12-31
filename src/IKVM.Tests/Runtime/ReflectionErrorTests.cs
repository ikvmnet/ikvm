using System;
using System.Linq;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using java.lang.reflect;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests which exception the caller of <see cref="Method.invoke(object, object[])"/> gets if the call isn't possible or the
/// method throws one.
/// </summary>
[TestClass]
public class ReflectionErrorTests
{

    /// <summary>
    /// A method of each kind that the errors need, and a class whose static initializer fails.
    /// </summary>
    const string Source = """
        public class Called {

            public static int add(int a, int b) { return a + b; }

            public static void fail() { throw new IllegalStateException("thrown by the method"); }

            public int get() { return 5; }

            public static class Broken {

                static int value = Integer.parseInt("x");

                public static int get() { return value; }

            }

        }
        """;

    static java.lang.Class called;
    static java.lang.Class broken;

    /// <summary>
    /// Compiles the classes that the tests use.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void Initialize(TestContext context)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit("Called", Source)]);
        compiler.Compile();
        called = compiler.GetClass("Called");
        broken = compiler.GetClass("Called$Broken");
    }

    /// <summary>
    /// Finds a method by its name.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <returns></returns>
    static Method GetMethod(java.lang.Class type, string name)
    {
        return type.getDeclaredMethods().Single(i => i.getName() == name);
    }

    /// <summary>
    /// Calls a method that can't be called this way, twice, because only the first call has the code of the accessor compiled,
    /// and checks the exception. Its stack trace begins with the call, without a method of the runtime.
    /// </summary>
    /// <typeparam name="TException">The expected exception.</typeparam>
    /// <param name="method"></param>
    /// <param name="target"></param>
    /// <param name="arguments"></param>
    /// <param name="message">The expected message.</param>
    /// <param name="hasCause">Whether the exception is expected to have a cause.</param>
    static void ShouldThrow<TException>(Method method, object target, object[] arguments, string message, bool hasCause)
        where TException : java.lang.Throwable
    {
        for (int i = 0; i < 2; i++)
        {
            var e = method.Invoking(m => m.invoke(target, arguments)).Should().ThrowExactly<TException>().Which;
            e.getMessage().Should().Be(message);
            (e.getCause() != null).Should().Be(hasCause);
            e.getStackTrace()[0].toString().Should().StartWith("java.lang.reflect.Method.invoke(");
        }
    }

    /// <summary>
    /// A method has to be called with as many arguments as it has parameters.
    /// </summary>
    [TestMethod]
    public void WrongNumberOfArguments()
    {
        const string message = "wrong number of arguments";
        var one = java.lang.Integer.valueOf(1);
        ShouldThrow<java.lang.IllegalArgumentException>(GetMethod(called, "add"), null, null, message, false);
        ShouldThrow<java.lang.IllegalArgumentException>(GetMethod(called, "add"), null, [one], message, false);
        ShouldThrow<java.lang.IllegalArgumentException>(GetMethod(called, "add"), null, [one, one, one], message, false);
        ShouldThrow<java.lang.IllegalArgumentException>(GetMethod(called, "get"), called.newInstance(), [one], message, false);
    }

    /// <summary>
    /// The message names the parameter that an argument doesn't fit.
    /// </summary>
    [TestMethod]
    public void WrongArgument()
    {
        var one = java.lang.Integer.valueOf(1);
        ShouldThrow<java.lang.IllegalArgumentException>(GetMethod(called, "add"), null, ["1", one], "argument type mismatch on parameter 0", true);
        ShouldThrow<java.lang.IllegalArgumentException>(GetMethod(called, "add"), null, [one, "1"], "argument type mismatch on parameter 1", true);
        ShouldThrow<java.lang.IllegalArgumentException>(GetMethod(called, "add"), null, [one, null], "exception on parameter 1", true);
    }

    /// <summary>
    /// An instance method needs an object of its class.
    /// </summary>
    [TestMethod]
    public void MissingOrWrongTarget()
    {
        const string message = "object is not an instance of declaring class";
        ShouldThrow<java.lang.NullPointerException>(GetMethod(called, "get"), null, [], message, false);
        ShouldThrow<java.lang.IllegalArgumentException>(GetMethod(called, "get"), "an object of another class", [], message, true);
    }

    /// <summary>
    /// The exception of the method is the cause of the one that the caller gets.
    /// </summary>
    [TestMethod]
    public void ExceptionOfTheMethod()
    {
        var method = GetMethod(called, "fail");
        ShouldThrow<InvocationTargetException>(method, null, [], null, true);
        method.Invoking(m => m.invoke(null, [])).Should().Throw<InvocationTargetException>().Which.getCause()
            .Should().BeOfType<java.lang.IllegalStateException>().Which.getMessage().Should().Be("thrown by the method");
    }

    /// <summary>
    /// The first call runs the static initializer. Its error isn't wrapped, and later calls find a class that can't be used.
    /// </summary>
    /// <remarks>
    /// Only Java code gets the errors as Java exceptions, so they have to be translated here.
    /// </remarks>
    [TestMethod]
    public void FailingInitializer()
    {
        var method = GetMethod(broken, "get");
        var errors = Enumerable.Range(0, 3).Select(_ => method.Invoking(m => m.invoke(null, [])).Should().Throw<Exception>().Which)
            .Select(ikvm.runtime.Util.mapException).Select(e => e.GetType()).ToArray();
        errors.Should().Equal(typeof(java.lang.ExceptionInInitializerError), typeof(java.lang.NoClassDefFoundError), typeof(java.lang.NoClassDefFoundError));
    }

}
