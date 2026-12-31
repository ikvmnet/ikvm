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
        import java.lang.invoke.MethodHandle;
        import java.lang.invoke.MethodHandles;
        import java.lang.invoke.MethodType;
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

            static class StaticField {
                static int value = 5;
            }

            static class VolatileStaticField {
                static volatile int value = 6;
            }

            static class InstanceField {
                int value = 7;
            }

            /** Gets one of the three classes above without using it. Code that names their fields would link these. */
            static Class<?> find(String name) throws Throwable {
                return Class.forName("UnusedTypeHandleTest$" + name, false, UnusedTypeHandleTest.class.getClassLoader());
            }

            public static Object getterForStaticField() throws Throwable {
                return MethodHandles.lookup().findStaticGetter(find("StaticField"), "value", int.class).invokeWithArguments();
            }

            public static Object getterForVolatileStaticField() throws Throwable {
                return MethodHandles.lookup().findStaticGetter(find("VolatileStaticField"), "value", int.class).invokeWithArguments();
            }

            public static Object setterForStaticField() throws Throwable {
                Class<?> type = find("StaticField");
                MethodHandles.lookup().findStaticSetter(type, "value", int.class).invokeWithArguments(8);
                return MethodHandles.lookup().findStaticGetter(type, "value", int.class).invokeWithArguments();
            }

            /** Converts the handle before there is an object of the class. */
            public static Object getterForInstanceField() throws Throwable {
                Class<?> type = find("InstanceField");
                MethodHandle getter = MethodHandles.lookup().findGetter(type, "value", int.class).asType(MethodType.genericMethodType(1));
                return (Object) getter.invokeExact((Object) type.newInstance());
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

    /// <summary>
    /// A handle for a field can be converted to other types before anything has used the class of the field. <c>invokeWithArguments</c> does that, too.
    /// </summary>
    /// <param name="testCase"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("getterForStaticField", 5)]
    [DataRow("getterForVolatileStaticField", 6)]
    [DataRow("getterForInstanceField", 7)]
    [DataRow("setterForStaticField", 8)]
    public void HandleOfUnusedClassIsConverted(string testCase, int expected)
    {
        Run(testCase).Should().Be(global::java.lang.Integer.valueOf(expected));
    }

}
