using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang.invoke;

/// <summary>
/// Method handles that are the first to use a class or an array type. The runtime compiles a class when something uses it for the first time, and a handle
/// can't refer to it before that. For an array type it doesn't count that the program creates such arrays, or uses the class of its elements.
/// </summary>
[TestClass]
public class UnusedTypeHandleTests
{

    /// <summary>
    /// Name of the Java class with the test cases.
    /// </summary>
    const string ClassName = "UnusedTypeHandleTest";

    /// <summary>
    /// Every public static method is a test case that returns its result.
    /// </summary>
    const string Source = """
        import java.lang.invoke.MethodHandles;
        import java.lang.reflect.Field;

        public class UnusedTypeHandleTest {

            public static class Element { }

            /** Only the field may name this class. Code that uses it would have it compiled. */
            public static class Unused { }

            public Element[] array;
            public Unused unused;

            /** Stores a value of which the handle has to check the type, and returns whether it is in the field then. */
            static Object store(String name, Object value) throws Throwable {
                UnusedTypeHandleTest o = new UnusedTypeHandleTest();
                Field field = UnusedTypeHandleTest.class.getField(name);
                MethodHandles.lookup().unreflectSetter(field).invoke(o, value);
                return field.get(o) == value;
            }

            public static Object setterForArray() throws Throwable {
                return store("array", new Element[1]);
            }

            public static Object setterForUnusedClass() throws Throwable {
                return store("unused", null);
            }

            public static Object identityOfArray() throws Throwable {
                Object value = new Element[1];
                return (Object) MethodHandles.identity(Element[].class).invoke(value) == value;
            }

            public static Object identityOfUnusedClass() throws Throwable {
                Class<?> type = UnusedTypeHandleTest.class.getField("unused").getType();
                return (Object) MethodHandles.identity(type).invoke((Object) null) == null;
            }

            public static Object setterForElement() throws Throwable {
                Object[] array = new Element[1];
                Object value = new Element();
                MethodHandles.arrayElementSetter(Element[].class).invoke((Object) array, 0, value);
                return array[0] == value;
            }

            public static Object arrayOfWrongType() throws Throwable {
                return store("array", new Object[1]);
            }

        }
        """;

    /// <summary>
    /// Compiles the Java class for a single test, so that nothing has used its types before, and runs a test case.
    /// </summary>
    /// <param name="testCase">The name of the test case.</param>
    /// <returns>The result of the test case.</returns>
    static object Run(string testCase)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source)]);
        compiler.Compile();
        return compiler.GetClass(ClassName).getMethod(testCase).invoke(null);
    }

    /// <summary>
    /// A handle can cast its argument to a type that nothing has used yet.
    /// </summary>
    /// <param name="testCase"></param>
    [TestMethod]
    [DataRow("setterForArray")]
    [DataRow("setterForUnusedClass")]
    [DataRow("identityOfArray")]
    [DataRow("identityOfUnusedClass")]
    [DataRow("setterForElement")]
    public void HandleCastsToUnusedType(string testCase)
    {
        Run(testCase).Should().Be(global::java.lang.Boolean.TRUE);
    }

    /// <summary>
    /// The handle still refuses an array of another type.
    /// </summary>
    [TestMethod]
    public void HandleRefusesArrayOfWrongType()
    {
        var run = () => Run("arrayOfWrongType");
        run.Should().Throw<global::java.lang.reflect.InvocationTargetException>()
            .Which.getCause().Should().BeOfType<global::java.lang.ClassCastException>();
    }

}
