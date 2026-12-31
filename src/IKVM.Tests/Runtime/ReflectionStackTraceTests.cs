using System.Linq;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using java.lang.reflect;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests that a method called by reflection is on the stack while it runs, however small it is. .NET puts small methods into
/// their callers, and then they are missing in stack traces and for code that looks for its caller.
/// </summary>
[TestClass]
public class ReflectionStackTraceTests
{

    /// <summary>
    /// Methods of a few bytes that only call another one. That one always throws, and .NET never inlines such a method.
    /// </summary>
    const string Source = """
        public class Reflected {

            static int fail() {
                throw new IllegalStateException();
            }

            public static class Open {

                public static void staticVoid() { fail(); }

                public static int staticInt() { return fail(); }

                public static int staticWithArguments(int i, String s) { return fail(); }

                private static int privateStatic() { return fail(); }

                public int virtual() { return fail(); }

                public final void finalVoid() { fail(); }

                public final int finalInt() { return fail(); }

                private int privateInt() { return fail(); }

            }

            public static final class Closed {

                public int inFinalClass() { return fail(); }

            }

            public interface Contract {

                static int inInterface() { return fail(); }

            }

            public static class Initialized {

                static Object value = new Object();

                public static int afterInitializer() { return fail(); }

            }

        }
        """;

    static InMemoryCompiler compiler;

    /// <summary>
    /// Compiles the classes that the tests use.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void Initialize(TestContext context)
    {
        compiler = new InMemoryCompiler([new InMemoryCodeUnit("Reflected", Source)]);
        compiler.Compile();
    }

    /// <summary>
    /// The first call has the code of the accessor compiled, and later ones go directly to that code. The method is in the
    /// stack trace of all of them.
    /// </summary>
    /// <param name="className"></param>
    /// <param name="methodName"></param>
    /// <param name="arguments"></param>
    [TestMethod]
    [DataRow("Open", "staticVoid")]
    [DataRow("Open", "staticInt")]
    [DataRow("Open", "staticWithArguments", 1, "s")]
    [DataRow("Open", "privateStatic")]
    [DataRow("Open", "virtual")]
    [DataRow("Open", "finalVoid")]
    [DataRow("Open", "finalInt")]
    [DataRow("Open", "privateInt")]
    [DataRow("Closed", "inFinalClass")]
    [DataRow("Contract", "inInterface")]
    [DataRow("Initialized", "afterInitializer")]
    public void MethodIsInStackTrace(string className, string methodName, params object[] arguments)
    {
        var type = compiler.GetClass("Reflected$" + className);
        var method = type.getDeclaredMethods().Single(i => i.getName() == methodName);
        method.setAccessible(true);
        var target = Modifier.isStatic(method.getModifiers()) ? null : type.newInstance();
        var javaArguments = arguments.Select(i => i is int n ? java.lang.Integer.valueOf(n) : i).ToArray();

        for (int i = 0; i < 3; i++)
            method.Invoking(m => m.invoke(target, javaArguments))
                .Should().Throw<InvocationTargetException>().Which.getCause()
                .Should().BeOfType<java.lang.IllegalStateException>().Which.getStackTrace().Take(2).Select(e => e.getMethodName())
                .Should().Equal("fail", methodName);
    }

}
