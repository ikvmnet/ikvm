using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang.invoke;

/// <summary>
/// Method handles that are called on <c>null</c>. For .NET, a method that is called without virtual dispatch can run on <c>null</c>, for Java it can't.
/// </summary>
[TestClass]
public class NullReceiverHandleTests
{

    /// <summary>
    /// Name of the Java class with the test cases.
    /// </summary>
    const string ClassName = "NullReceiverHandleTest";

    /// <summary>
    /// Every public static method is a test case that calls a method on <c>null</c>. None of these methods uses <c>this</c>.
    /// </summary>
    const string Source = """
        import java.lang.invoke.MethodHandle;
        import java.lang.invoke.MethodHandles;
        import java.lang.invoke.MethodType;

        public class NullReceiverHandleTest {

            interface Named {

                default String defaultMethod() {
                    return "ran";
                }

            }

            static class Base {

                String superclassMethod() {
                    return "ran";
                }

                private String privateMethod() {
                    return "ran";
                }

                final String finalMethod() {
                    return "ran";
                }

            }

            static class Derived extends Base implements Named { }

            static final MethodType TYPE = MethodType.methodType(String.class);

            static MethodHandle find(Class<?> type, String name, Class<?> caller) throws Throwable {
                return MethodHandles.lookup().in(caller).findSpecial(type, name, TYPE, caller);
            }

            public static Object superclassMethod() throws Throwable {
                return (String) find(Base.class, "superclassMethod", Derived.class).invokeExact((Derived) null);
            }

            public static Object privateMethod() throws Throwable {
                return (String) find(Base.class, "privateMethod", Base.class).invokeExact((Base) null);
            }

            public static Object defaultMethod() throws Throwable {
                return (String) find(Named.class, "defaultMethod", Derived.class).invokeExact((Derived) null);
            }

            /** The method is called by the code that converts the handle. */
            public static Object convertedHandle() throws Throwable {
                return find(Base.class, "superclassMethod", Derived.class).invokeWithArguments((Object) null);
            }

            /** For a final method, virtual dispatch isn't needed. */
            public static Object convertedHandleOfFinalMethod() throws Throwable {
                return MethodHandles.lookup().findVirtual(Base.class, "finalMethod", TYPE).invokeWithArguments((Object) null);
            }

        }
        """;

    /// <summary>
    /// The call throws a <c>NullPointerException</c> instead of running the method.
    /// </summary>
    /// <param name="testCase"></param>
    [TestMethod]
    [DataRow("superclassMethod")]
    [DataRow("privateMethod")]
    [DataRow("defaultMethod")]
    [DataRow("convertedHandle")]
    [DataRow("convertedHandleOfFinalMethod")]
    public void MethodDoesNotRunOnNull(string testCase)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source)]);
        compiler.Compile();

        var run = () => compiler.GetClass(ClassName).getMethod(testCase).invoke(null);
        run.Should().Throw<global::java.lang.reflect.InvocationTargetException>()
            .Which.getCause().Should().BeOfType<global::java.lang.NullPointerException>();
    }

}
