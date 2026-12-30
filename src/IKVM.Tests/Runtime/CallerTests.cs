#if NET

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests that the methods, constructors and static initializers of a class that can be unloaded are on the stack while they
/// wait for others or for the runtime. .NET optimizes such a class at the first call, but stack traces and code that looks for
/// its caller need them.
/// </summary>
/// <remarks>
/// .NET Framework optimizes every class at the first call, so there it isn't a question of unloading.
/// </remarks>
[TestClass]
public class CallerTests
{

    /// <summary>
    /// Name of the class that the tests load.
    /// </summary>
    const string ClassName = "CallerTest";

    /// <summary>
    /// The class that the tests load. Each of its public methods returns what is found on the stack while it waits, or which
    /// method has caused an exception.
    /// </summary>
    const string Source = """
        import java.io.*;

        public class CallerTest {

            // the names of the methods of these classes on the stack
            static String methods() {
                StringBuilder sb = new StringBuilder();
                for (StackTraceElement e : new Throwable().getStackTrace())
                    if (e.getClassName().startsWith("CallerTest"))
                        sb.append(e.getMethodName()).append(' ');
                return sb.toString();
            }

            public static String stackTrace() { return first(); }

            static String first() { return second(); }

            static String second() { return third(); }

            static String third() { return methods(); }

            interface Steps {

                default String defaultMethod() { return Steps.staticMethod(); }

                static String staticMethod() { return methods(); }

            }

            public static String interfaceMethods() { return new Steps() { }.defaultMethod(); }

            interface Constants { String VALUE = methods(); }

            // the interface is only initialized when the method reads the field
            static class Reader implements Constants { static String read() { return VALUE; } }

            public static String interfaceInitializer() { return Reader.read(); }

            // finds out which class calls it with a fixed number of steps, as JNA and Log4j do
            static class Library {

                static String found;

                static Class<?>[] classes() {
                    return new SecurityManager() { protected Class<?>[] getClassContext() { return super.getClassContext(); } }.getClassContext();
                }

                static String caller() { return classes()[3].getName(); }

                static void remember() { found = classes()[3].getName(); }

            }

            public static String callingClass() { return Library.caller(); }

            // has a field like the usual one for a logger
            static class Service { final String caller = Library.caller(); }

            public static String constructor() { return new Service().caller; }

            static class Initialized {

                static { try { Integer.parseInt("x"); } catch (NumberFormatException e) { Library.found = null; } Library.remember(); }

                static void initialize() { }

            }

            public static String staticInitializer() { Initialized.initialize(); return Library.found; }

            static class Data implements Serializable { public String toString() { return "data"; } }

            static byte[] write() throws IOException {
                ByteArrayOutputStream b = new ByteArrayOutputStream();
                try (ObjectOutputStream out = new ObjectOutputStream(b)) { out.writeObject(new Data()); }
                return b.toByteArray();
            }

            // the stream looks for the class of the object in the class loader of the nearest method on the stack
            public static Object readObject() throws IOException, ClassNotFoundException {
                ObjectInputStream in;
                try { in = new ObjectInputStream(new ByteArrayInputStream(write())); } catch (StreamCorruptedException e) { return "damaged"; }
                return in.readObject();
            }

            // which method of this class the stack trace of an exception names first
            static String cause(Runnable r) {
                try { r.run(); } catch (RuntimeException | LinkageError e) {
                    for (StackTraceElement x : e.getStackTrace())
                        if (x.getClassName().equals("CallerTest"))
                            return x.getMethodName();
                }
                return null;
            }

            static void copy(int[] from, int[] to, int length) { System.arraycopy(from, 0, to, 0, length); }

            public static String arrayCopy() { return cause(() -> copy(new int[1], new int[1], 2)); }

            static int[][] create(int length) { return new int[1][length]; }

            public static String arrayOfArrays() { return cause(() -> create(-1)); }

            static void lock(Object o) { synchronized (o) { } }

            public static String synchronizedBlock() { return cause(() -> lock(null)); }

            static synchronized int divide(int a, int b) { return a / b; }

            public static String synchronizedMethod() { return cause(() -> divide(1, 0)); }

            static boolean isMissing(Object o) { return o instanceof Missing; }

            public static String missingClass() { return cause(() -> isMissing("")); }

        }
        """;

    /// <summary>
    /// A class that the first one names, and that its class loader doesn't find.
    /// </summary>
    const string MissingSource = "public class Missing { }";

    /// <summary>
    /// Has the class that the tests load.
    /// </summary>
    static InMemoryCompiler compiler;

    /// <summary>
    /// Compiles the class that the tests load.
    /// </summary>
    /// <param name="context">Not used.</param>
    [ClassInitialize]
    public static void Initialize(TestContext context)
    {
        compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source), new InMemoryCodeUnit("Missing", MissingSource)]);
        compiler.Compile();
    }

    /// <summary>
    /// Calls a method for the first time, in a class loader of its own.
    /// </summary>
    /// <param name="name">The method to call.</param>
    /// <param name="expected">What the method has to return.</param>
    [TestMethod]
    [DataRow("stackTrace", "methods third second first stackTrace ")]
    [DataRow("callingClass", ClassName)]
    [DataRow("constructor", ClassName + "$Service")]
    [DataRow("staticInitializer", ClassName + "$Initialized")]
    [DataRow("readObject", "data")]
    [DataRow("interfaceMethods", "methods staticMethod defaultMethod interfaceMethods ")]
    [DataRow("interfaceInitializer", "methods <clinit> read interfaceInitializer ")]
    [DataRow("arrayCopy", "copy")]
    [DataRow("arrayOfArrays", "create")]
    [DataRow("synchronizedBlock", "lock")]
    [DataRow("synchronizedMethod", "divide")]
    [DataRow("missingClass", "isMissing")]
    public void CallersAreOnTheStack(string name, string expected)
    {
        // methods of classes that stay can still be missing: once they are warm, and at the first call if reflection makes it, as here
        Unloading.SkipIfNotSupported();

        var c = new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), compiler, ClassName).loadClass(ClassName);
        c.getMethod(name).invoke(null).ToString().Should().Be(expected);
    }

}

#endif
