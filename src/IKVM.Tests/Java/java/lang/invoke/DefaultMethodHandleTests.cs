using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang.invoke;

/// <summary>
/// Method handles that run the default method of an interface even if a class overrides it, as <c>Greeter.super.greet(guest)</c> does in Java. On Java 8,
/// libraries make them when a proxy has to run a default method. The interfaces are compiled at run time.
/// </summary>
[TestClass]
public class DefaultMethodHandleTests
{

    /// <summary>
    /// Name of the Java class with the test cases.
    /// </summary>
    const string ClassName = "DefaultMethodHandleTest";

    /// <summary>
    /// Every public static method is a test case that returns its result.
    /// </summary>
    const string Source = """
        import java.lang.invoke.MethodHandle;
        import java.lang.invoke.MethodHandleProxies;
        import java.lang.invoke.MethodHandles;
        import java.lang.invoke.MethodType;
        import java.lang.reflect.Constructor;
        import java.lang.reflect.Method;
        import java.lang.reflect.Proxy;
        import java.util.Comparator;

        public class DefaultMethodHandleTest {

            public interface Greeter {

                String name();

                default String greet(String guest) {
                    return "Hello " + guest + ", I am " + name();
                }

                default String join(byte a, long b, CharSequence c, double d, char e, short f, Object g, boolean h, int[] i) {
                    return "" + a + b + c + d + e + f + g + h + i[0];
                }

            }

            static class Robot implements Greeter {

                static MethodHandle findGreet() throws Throwable {
                    return MethodHandles.lookup().findSpecial(Greeter.class, "greet", MethodType.methodType(String.class, String.class), Robot.class);
                }

                static MethodHandle unreflect(String name) throws Throwable {
                    for (Method method : Greeter.class.getMethods())
                        if (method.getName().equals(name))
                            return MethodHandles.lookup().unreflectSpecial(method, Robot.class);

                    throw new NoSuchMethodException(name);
                }

                public String name() {
                    return "Robot";
                }

                public String greet(String guest) {
                    return "Beep";
                }

            }

            public static Object findSpecial() throws Throwable {
                return (String) Robot.findGreet().invokeExact(new Robot(), "you");
            }

            public static Object unreflectSpecial() throws Throwable {
                return (String) Robot.unreflect("greet").invokeExact(new Robot(), "you");
            }

            /** The handle is called by the code of another one, which converts the arguments. */
            public static Object invokeWithArguments() throws Throwable {
                return Robot.findGreet().invokeWithArguments(new Robot(), "you");
            }

            public static Object manyArguments() throws Throwable {
                return Robot.unreflect("join").invokeWithArguments(new Robot(), (byte) 1, 2L, "c", 4.5, 'e', (short) 6, "g", true, new int[] { 9 });
            }

            /** This is how libraries do it. */
            public static Object proxy() throws Throwable {
                Greeter greeter = (Greeter) Proxy.newProxyInstance(Greeter.class.getClassLoader(), new Class<?>[] { Greeter.class }, (proxy, method, args) -> {
                    if (!method.isDefault())
                        return "a proxy";

                    Constructor<MethodHandles.Lookup> lookup = MethodHandles.Lookup.class.getDeclaredConstructor(Class.class, int.class);
                    lookup.setAccessible(true);
                    return lookup.newInstance(method.getDeclaringClass(), MethodHandles.Lookup.PRIVATE)
                        .unreflectSpecial(method, method.getDeclaringClass())
                        .bindTo(proxy)
                        .invokeWithArguments(args);
                });

                return greeter.greet("you");
            }

            /** Only inherits the method. */
            interface Polite extends Greeter { }

            interface Loud extends Greeter {

                default String greet(String guest) {
                    return "HELLO " + guest;
                }

            }

            /** Inherits the method twice, but that of Loud overrides the other one. */
            interface PoliteAndLoud extends Polite, Loud { }

            interface Hidden {

                default String greet(String guest) {
                    return "Psst, " + guest;
                }

            }

            /** The runtime gives this interface a method of its own, because classes elsewhere can't use that of Hidden. */
            public interface Shown extends Hidden { }

            static class Butler extends Robot implements Polite { }

            static class Crier extends Robot implements PoliteAndLoud { }

            static class Agent implements Shown {

                public String greet(String guest) {
                    return "Beep";
                }

            }

            static Object callInherited(Class<?> type, Class<?> implementation) throws Throwable {
                return MethodHandles.lookup().in(implementation)
                    .findSpecial(type, "greet", MethodType.methodType(String.class, String.class), implementation)
                    .invokeWithArguments(implementation.newInstance(), "you");
            }

            public static Object inheritedMethod() throws Throwable {
                return callInherited(Polite.class, Butler.class);
            }

            public static Object mostSpecificMethod() throws Throwable {
                return callInherited(PoliteAndLoud.class, Crier.class);
            }

            public static Object methodOfHiddenInterface() throws Throwable {
                return callInherited(Shown.class, Agent.class);
            }

            public interface ByLength extends Comparator<String> { }

            static int compareLength(String a, String b) {
                return a.length() - b.length();
            }

            /** The class library makes a handle for the default method that ByLength inherits. */
            public static Object methodHandleProxy() throws Throwable {
                MethodHandle target = MethodHandles.lookup().findStatic(DefaultMethodHandleTest.class, "compareLength", MethodType.methodType(int.class, String.class, String.class));
                return "" + MethodHandleProxies.asInterfaceInstance(ByLength.class, target).reversed().compare("a", "abc");
            }

            /** The default method returns an object of a class that inherits it. */
            interface Plant {

                default Seed grow() {
                    return new Seed();
                }

            }

            static class Seed implements Plant { }

            /** The default method returns an object of a class that overrides it, but calls it. */
            interface Animal {

                default Egg lay() {
                    return new Egg();
                }

            }

            static class Egg implements Animal {

                public Egg lay() {
                    return Animal.super.lay();
                }

            }

            static class Garden implements Plant, Animal {

                static MethodHandles.Lookup lookup() {
                    return MethodHandles.lookup();
                }

            }

            /** Calls a default method, and then once more on the object that it has returned. Code that names the class of that object would have it compiled too early. */
            static Object callTwice(Class<?> type, String name, boolean handle) throws Throwable {
                Method method = type.getMethod(name);
                Object first = handle
                    ? Garden.lookup().unreflectSpecial(method, Garden.class).invokeWithArguments(new Garden())
                    : method.invoke(new Garden());

                return method.invoke(first).getClass().getSimpleName();
            }

            public static Object reflectionAndInheritedMethod() throws Throwable {
                return callTwice(Plant.class, "grow", false);
            }

            public static Object handleAndInheritedMethod() throws Throwable {
                return callTwice(Plant.class, "grow", true);
            }

            public static Object reflectionAndSuperCall() throws Throwable {
                return callTwice(Animal.class, "lay", false);
            }

            public static Object handleAndSuperCall() throws Throwable {
                return callTwice(Animal.class, "lay", true);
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
    /// The handle runs the default method and not the one of the class, no matter how it is made and called.
    /// </summary>
    /// <param name="testCase"></param>
    [TestMethod]
    [DataRow("findSpecial")]
    [DataRow("unreflectSpecial")]
    [DataRow("invokeWithArguments")]
    public void HandleRunsDefaultMethod(string testCase)
    {
        Run(testCase).Should().Be("Hello you, I am Robot");
    }

    /// <summary>
    /// The interface can also inherit the default method. If it inherits several, the most specific one runs.
    /// </summary>
    /// <param name="testCase"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("inheritedMethod", "Hello you, I am Robot")]
    [DataRow("mostSpecificMethod", "HELLO you")]
    [DataRow("methodOfHiddenInterface", "Psst, you")]
    [DataRow("methodHandleProxy", "2")]
    public void HandleRunsInheritedMethod(string testCase, string expected)
    {
        Run(testCase).Should().Be(expected);
    }

    /// <summary>
    /// A proxy can run the default method of its interface.
    /// </summary>
    [TestMethod]
    public void ProxyRunsDefaultMethod()
    {
        Run("proxy").Should().Be("Hello you, I am a proxy");
    }

    /// <summary>
    /// The default method gets its arguments, also if there are too many of them for a single delegate type.
    /// </summary>
    [TestMethod]
    public void DefaultMethodGetsItsArguments()
    {
        Run("manyArguments").Should().Be("12c4.5e6gtrue9");
    }

    /// <summary>
    /// When the default method is called for the first time, the class that it returns has to be compiled, and the code of that class calls the default method
    /// itself. The handle needs the finished .NET method, but this code must not refer to it. .NET would ask for the class that is just being compiled.
    /// </summary>
    /// <param name="testCase"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("reflectionAndInheritedMethod", "Seed")]
    [DataRow("handleAndInheritedMethod", "Seed")]
    [DataRow("reflectionAndSuperCall", "Egg")]
    [DataRow("handleAndSuperCall", "Egg")]
    public void DefaultMethodCanReturnClassThatUsesIt(string testCase, string expected)
    {
        Run(testCase).Should().Be(expected);
    }

}
