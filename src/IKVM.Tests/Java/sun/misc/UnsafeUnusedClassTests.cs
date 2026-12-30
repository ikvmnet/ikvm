using FluentAssertions;

using IKVM.Java.Tests.Util;

using java.lang;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.sun.misc;

/// <summary>
/// Accesses fields before anything else has used their class or the class that is their type. IKVM hasn't finished such a class yet.
/// </summary>
[TestClass]
public class UnsafeUnusedClassTests
{

    /// <summary>
    /// Name of the Java class with the tests.
    /// </summary>
    const string ClassName = "UnsafeUnusedClassTest";

    /// <summary>
    /// Nothing else uses the types of the fields, and the classes with the static fields. A class literal would finish them.
    /// </summary>
    const string Source = """
        import java.lang.invoke.*;
        import java.lang.reflect.Field;

        import sun.misc.Unsafe;

        public class UnsafeUnusedClassTest {

            static class StaticObject { static volatile Object f; }
            static class StaticInt { static volatile int f; }
            static class StaticText { static volatile CharSequence f; }

            static class Type1 { }
            static class Type2 { }
            static class Fields { volatile Type1 f; static volatile Type2 g; }

            static final Unsafe U;

            static {
                try {
                    Field f = Unsafe.class.getDeclaredField("theUnsafe");
                    f.setAccessible(true);
                    U = (Unsafe) f.get(null);
                } catch (ReflectiveOperationException e) {
                    throw new Error(e);
                }
            }

            /** Stores in a static field with a method handle and loads it again. */
            public static String handle(String name, Class<?> type, Object value) throws Throwable {
                Class<?> c = Class.forName("UnsafeUnusedClassTest$" + name, false, UnsafeUnusedClassTest.class.getClassLoader());
                MethodHandles.lookup().findStaticSetter(c, "f", type).invoke(value);
                return String.valueOf(MethodHandles.lookup().findStaticGetter(c, "f", type).invoke());
            }

            public static String handles() throws Throwable {
                return handle("StaticObject", Object.class, "a") + handle("StaticInt", int.class, 1) + handle("StaticText", CharSequence.class, "b");
            }

            /** Calls every volatile method for a field that is null. */
            static String all(Object base, long offset) {
                U.putObjectVolatile(base, offset, null);
                U.putOrderedObject(base, offset, null);
                return U.getObjectVolatile(base, offset) + " " + U.compareAndSwapObject(base, offset, null, null) + " " + U.getAndSetObject(base, offset, null);
            }

            public static String fieldType() throws Exception {
                return all(new Fields(), U.objectFieldOffset(Fields.class.getDeclaredField("f")));
            }

            /** The comparison comes first here, before a store has finished the class. */
            public static String staticFieldType() throws Exception {
                Field g = Fields.class.getDeclaredField("g");
                return U.compareAndSwapObject(U.staticFieldBase(g), U.staticFieldOffset(g), null, null) + " " + all(U.staticFieldBase(g), U.staticFieldOffset(g));
            }

        }
        """;

    /// <summary>
    /// The compiled Java class.
    /// </summary>
    static Class clazz;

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
    /// Every method works, although nothing has used the class before.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("handles", "a1b")]
    [DataRow("fieldType", "null true null")]
    [DataRow("staticFieldType", "true null true null")]
    public void FieldIsAccessible(string method, string expected)
    {
        clazz.getMethod(method).invoke(null).Should().Be(expected);
    }

}
