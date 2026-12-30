using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang.invoke;

/// <summary>
/// Loads a static volatile field with a method handle before anything else has used its class. IKVM hasn't finished such a class yet.
/// </summary>
[TestClass]
public class VolatileFieldGetterTests
{

    /// <summary>
    /// Name of the Java class with the fields.
    /// </summary>
    const string ClassName = "VolatileFieldGetterTest";

    /// <summary>
    /// Each nested class is only used by one test, and only by its name. None has a static initializer, because a method handle would run that first.
    /// </summary>
    const string Source = """
        import java.lang.invoke.MethodHandles;

        public class VolatileFieldGetterTest {

            static class WithObject { static volatile Object f; }
            static class WithText { static volatile CharSequence f; }
            static class WithInt { static volatile int f; }
            static class WithLong { static volatile long f; }

            public static String load(String name, Class<?> type) throws Throwable {
                Class<?> c = Class.forName("VolatileFieldGetterTest$" + name, false, VolatileFieldGetterTest.class.getClassLoader());
                return String.valueOf(MethodHandles.lookup().findStaticGetter(c, "f", type).invoke());
            }

            public static String loadObject() throws Throwable { return load("WithObject", Object.class); }
            public static String loadText() throws Throwable { return load("WithText", CharSequence.class); }
            public static String loadInt() throws Throwable { return load("WithInt", int.class); }
            public static String loadLong() throws Throwable { return load("WithLong", long.class); }

        }
        """;

    /// <summary>
    /// The compiled Java class.
    /// </summary>
    static global::java.lang.Class clazz;

    /// <summary>
    /// Compiles the Java class.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source)]);
        compiler.Compile();
        clazz = compiler.GetClass(ClassName);
    }

    /// <summary>
    /// The field has its default value.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("loadObject", "null")]
    [DataRow("loadText", "null")]
    [DataRow("loadInt", "0")]
    [DataRow("loadLong", "0")]
    public void FieldIsLoaded(string method, string expected)
    {
        clazz.getMethod(method).invoke(null).Should().Be(expected);
    }

}
