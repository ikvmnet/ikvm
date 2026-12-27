using System;
using System.Linq;
using System.Reflection;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Runs methods that use a class that was missing when they were compiled, and is there when they run. Their code calls a
/// helper of the runtime for each use of the class.
/// </summary>
[TestClass]
public class CompilerMissingClassTests
{

    /// <summary>
    /// The class with the methods, and the one that is missing when they are compiled.
    /// </summary>
    const string Source = """
        import java.util.function.Function;
        import java.util.function.Supplier;

        public class CompilerMissingClass {

            static Object create(String s) { return new CompilerLate(s); }

            static Object newArray(int n) { return new CompilerLate[n]; }

            static Object newArrays(int n, int m) { return new CompilerLate[n][m]; }

            static int length(CompilerLate[] a) { return a.length; }

            static Object load(CompilerLate[] a, int i) { return a[i]; }

            static void store(CompilerLate[] a, int i, CompilerLate v) { a[i] = v; }

            static Object cast(Object o) { return (CompilerLate) o; }

            static boolean instanceOf(Object o) { return o instanceof CompilerLate; }

            static String catchIt(RuntimeException e) { try { throw e; } catch (CompilerLate x) { return "late"; } catch (RuntimeException x) { return "other"; } }

            static Supplier<Object> capture(CompilerLate v) { return () -> v; }

            static Function<CompilerLate, String> function() { return v -> v.getMessage(); }

            static String manyArguments() { return CompilerLate.join(1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24); }

        }

        class CompilerLate extends RuntimeException {

            CompilerLate(String s) { super(s); }

            static String join(int a1, int a2, int a3, int a4, int a5, int a6, int a7, int a8, int a9, int a10, int a11, int a12, int a13, int a14, int a15, int a16, int a17, int a18, int a19, int a20, int a21, int a22, int a23, int a24) {
                return a1 + "," + a2 + "," + a3 + "," + a4 + "," + a5 + "," + a6 + "," + a7 + "," + a8 + "," + a9 + "," + a10 + "," + a11 + "," + a12 + "," + a13 + "," + a14 + "," + a15 + "," + a16 + "," + a17 + "," + a18 + "," + a19 + "," + a20 + "," + a21 + "," + a22 + "," + a23 + "," + a24;
            }

        }
        """;

    /// <summary>
    /// The .NET type of the class with the methods.
    /// </summary>
    static Type s_type;

    /// <summary>
    /// The class that was missing.
    /// </summary>
    static java.lang.Class s_late;

    /// <summary>
    /// Compiles the class to IL before the class that it uses is defined.
    /// </summary>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit("CompilerMissingClass", Source)]);
        compiler.Compile();

        var loader = new ByteArrayClassLoader();
        s_type = LoadedClass.Load(loader, "CompilerMissingClass", compiler.GetClassBytes("CompilerMissingClass")).GetRuntimeType();
        s_late = loader.Define("CompilerLate", compiler.GetClassBytes("CompilerLate"));
    }

    /// <summary>
    /// Calls one of the methods and returns its result, or throws what it throws.
    /// </summary>
    static object Invoke(string name, params object[] args)
    {
        try
        {
            return s_type.GetMethod(name, BindingFlags.DeclaredOnly | BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);
        }
        catch (TargetInvocationException e)
        {
            throw e.InnerException;
        }
    }

    /// <summary>
    /// The class was missing, or the other tests would show nothing.
    /// </summary>
    [TestMethod]
    public void ClassIsMissingWhenMethodsAreCompiled()
    {
        // a parameter of a type that could not be loaded is an object
        s_type.GetMethod("length", BindingFlags.NonPublic | BindingFlags.Static).GetParameters()[0].ParameterType.Should().Be(typeof(object));
    }

    /// <summary>
    /// Arrays of the class, with one and with two dimensions, are created, read and written.
    /// </summary>
    [TestMethod]
    public void Arrays()
    {
        var o = Invoke("create", "a");
        var array = Invoke("newArray", 3);
        global::ikvm.extensions.ExtensionMethods.getClass(array).getComponentType().Should().BeSameAs(s_late);
        Invoke("length", array).Should().Be(3);
        Invoke("store", array, 1, o);
        Invoke("load", array, 1).Should().BeSameAs(o);
        Invoke("load", array, 2).Should().BeNull();

        var arrays = (Array)Invoke("newArrays", 2, 4);
        arrays.Length.Should().Be(2);
        global::ikvm.extensions.ExtensionMethods.getClass(arrays.GetValue(1)).getComponentType().Should().BeSameAs(s_late);
        Invoke("length", arrays.GetValue(1)).Should().Be(4);
    }

    /// <summary>
    /// A cast and an 'instanceof' tell objects of the class from others.
    /// </summary>
    [TestMethod]
    public void Casts()
    {
        var o = Invoke("create", "a");
        Invoke("cast", o).Should().BeSameAs(o);
        Invoke("cast", [null]).Should().BeNull();
        FluentActions.Invoking(() => Invoke("cast", "a string")).Should().Throw<java.lang.ClassCastException>();
        Invoke("instanceOf", o).Should().Be(true);
        Invoke("instanceOf", "a string").Should().Be(false);
        Invoke("instanceOf", [null]).Should().Be(false);
    }

    /// <summary>
    /// A catch clause for the class catches its exceptions, and leaves others to the next clause.
    /// </summary>
    [TestMethod]
    public void Catch()
    {
        Invoke("catchIt", Invoke("create", "a")).Should().Be("late");
        Invoke("catchIt", new java.lang.IllegalStateException()).Should().Be("other");
    }

    /// <summary>
    /// A call site whose signature names the class, and one whose bootstrap method gets a method type that names it.
    /// </summary>
    [TestMethod]
    public void Lambdas()
    {
        var o = Invoke("create", "a");
        ((java.util.function.Supplier)Invoke("capture", o)).get().Should().BeSameAs(o);
        ((java.util.function.Function)Invoke("function")).apply(o).Should().Be("a");
    }

    /// <summary>
    /// A method with so many arguments that the delegate type through which it is called packs them, in containers that
    /// contain each other. Each argument arrives in its place.
    /// </summary>
    [TestMethod]
    public void ManyArguments()
    {
        Invoke("manyArguments").Should().Be(string.Join(",", Enumerable.Range(1, 24)));
    }

}
