using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Tests.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang.invoke;

/// <summary>
/// <c>findSpecial</c> and <c>unreflectSpecial</c> with a method that is abstract in the class or interface that is named. Without virtual dispatch there is
/// nothing to call then, unless a superclass of the caller implements the method.
/// </summary>
[TestClass]
public class AbstractMethodHandleTests
{

    /// <summary>
    /// Name of the Java class with the test cases.
    /// </summary>
    const string ClassName = "AbstractMethodHandleTest";

    /// <summary>
    /// Every public static method is a test case that returns its result.
    /// </summary>
    const string Source = """
        import java.lang.invoke.MethodHandle;
        import java.lang.invoke.MethodHandles;
        import java.lang.invoke.MethodType;

        public class AbstractMethodHandleTest {

            interface Shape {
                String name();
            }

            /** Only inherits the method. */
            interface Solid extends Shape { }

            static abstract class Animal {
                public abstract String name();
            }

            static class Cat extends Animal implements Shape, Solid {

                public String name() {
                    return "Cat";
                }

            }

            static class Lion extends Cat {

                public String name() {
                    return "Lion";
                }

            }

            static MethodHandle find(Class<?> type, Class<?> caller) throws Throwable {
                return MethodHandles.lookup().in(caller).findSpecial(type, "name", MethodType.methodType(String.class), caller);
            }

            static MethodHandle unreflect(Class<?> type, Class<?> caller) throws Throwable {
                return MethodHandles.lookup().in(caller).unreflectSpecial(type.getMethod("name"), caller);
            }

            public static Object findInInterface() throws Throwable {
                return find(Shape.class, Cat.class);
            }

            public static Object findInSubinterface() throws Throwable {
                return find(Solid.class, Cat.class);
            }

            public static Object findInClass() throws Throwable {
                return find(Animal.class, Cat.class);
            }

            public static Object unreflectOfInterface() throws Throwable {
                return unreflect(Shape.class, Cat.class);
            }

            public static Object unreflectOfClass() throws Throwable {
                return unreflect(Animal.class, Cat.class);
            }

            /** Runs the method of Cat, the superclass of the caller. */
            public static Object implementedBySuperclass() throws Throwable {
                return find(Animal.class, Lion.class).invokeWithArguments(new Lion());
            }

        }
        """;

    /// <summary>
    /// Compiles the Java class, and runs a test case.
    /// </summary>
    /// <param name="testCase">The name of the test case.</param>
    /// <returns>The result of the test case.</returns>
    static object Run(string testCase)
    {
        var compiler = Compile(ClassName, Source);
        return compiler.GetClass(ClassName).getMethod(testCase).invoke(null);
    }

    /// <summary>
    /// Compiles Java source code.
    /// </summary>
    /// <param name="name">The name of the source file.</param>
    /// <param name="source">The source code.</param>
    /// <returns>The compiler, which has the class files.</returns>
    static InMemoryCompiler Compile(string name, string source)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(name, source)]);
        compiler.Compile();
        return compiler;
    }

    /// <summary>
    /// <c>findSpecial</c> refuses the method and names the reason.
    /// </summary>
    /// <param name="testCase"></param>
    [TestMethod]
    [DataRow("findInInterface")]
    [DataRow("findInSubinterface")]
    [DataRow("findInClass")]
    public void FindSpecialRefusesAbstractMethod(string testCase)
    {
        var run = () => Run(testCase);
        run.Should().Throw<global::java.lang.reflect.InvocationTargetException>()
            .Which.getCause().Should().BeOfType<global::java.lang.IllegalAccessException>()
            .Which.getCause().Should().BeOfType<global::java.lang.AbstractMethodError>();
    }

    /// <summary>
    /// <c>unreflectSpecial</c> throws the error itself.
    /// </summary>
    /// <param name="testCase"></param>
    [TestMethod]
    [DataRow("unreflectOfInterface")]
    [DataRow("unreflectOfClass")]
    public void UnreflectSpecialRefusesAbstractMethod(string testCase)
    {
        var run = () => Run(testCase);
        run.Should().Throw<global::java.lang.reflect.InvocationTargetException>()
            .Which.getCause().Should().BeOfType<global::java.lang.AbstractMethodError>();
    }

    /// <summary>
    /// The search starts at the superclass of the caller. That one implements the method, although it is abstract in the class that is named.
    /// </summary>
    [TestMethod]
    public void MethodOfSuperclassRuns()
    {
        Run("implementedBySuperclass").Should().Be("Cat");
    }

    /// <summary>
    /// The search passes over a static method with the same signature. javac refuses such a class, so it is compiled against another version of its superclass.
    /// </summary>
    [TestMethod]
    public void StaticMethodOfSuperclassIsIgnored()
    {
        var classes = Compile("Caller", """
            import java.lang.invoke.MethodHandles;
            import java.lang.invoke.MethodType;

            class Named {
                String name() { return "Named"; }
            }

            class Middle extends Named { }

            public class Caller extends Middle {

                String name() { return "Caller"; }

                public static Object call() throws Throwable {
                    return MethodHandles.lookup().findSpecial(Named.class, "name", MethodType.methodType(String.class), Caller.class).invokeWithArguments(new Caller());
                }

            }
            """);

        var middle = Compile("Middle", """
            class Named { }

            class Middle extends Named {
                static String name() { return "Middle"; }
            }
            """);

        var loader = new ByteArrayClassLoader();
        loader.Define("Named", classes.GetClassBytes("Named"));
        loader.Define("Middle", middle.GetClassBytes("Middle"));
        var caller = loader.Define("Caller", classes.GetClassBytes("Caller"));

        caller.getMethod("call").invoke(null).Should().Be("Named");
    }

}
