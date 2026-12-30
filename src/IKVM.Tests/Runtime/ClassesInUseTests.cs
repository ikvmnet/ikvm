using System;
using System.Runtime.CompilerServices;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using java.lang.invoke;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests that the classes of a class loader stay as long as something uses one of them. All of them have to stay, with
/// the values of their static fields, and the class loader has to find classes that nobody has used yet.
/// </summary>
[TestClass]
public class ClassesInUseTests
{

    /// <summary>
    /// The class that the tests hold on to in different ways. Its method 'use' needs a static field and a class that is
    /// loaded only then.
    /// </summary>
    const string Source = """
        import java.lang.annotation.*;
        import java.lang.invoke.*;
        import java.lang.reflect.*;
        import java.util.function.*;

        @Kept.Mark
        public class Kept implements Supplier<Object> {

            @Retention(RetentionPolicy.RUNTIME)
            public @interface Mark { }

            public enum Color { RED }

            public static class OwnException extends RuntimeException { }

            public static int number;

            // finds the class Later by its name, because IKVM loads what a class refers to together with it
            public static String use() {
                try {
                    return number + " " + Class.forName("Later").newInstance();
                } catch (ReflectiveOperationException e) {
                    throw new Error(e);
                }
            }

            public Object get() { return use(); }

            public static Object lambda() { Supplier<Object> s = () -> use(); return s; }

            public static Object methodReference() { Supplier<Object> s = Kept::use; return s; }

            public static Object lookup() { return MethodHandles.lookup(); }

            public static Object proxy() {
                return Proxy.newProxyInstance(Kept.class.getClassLoader(), new Class<?>[] { Supplier.class }, (proxy, method, args) -> use());
            }

            public static Object exception() { try { throw new OwnException(); } catch (OwnException e) { return e; } }

            // calls back, so that only this running method uses the class
            public static String run(Runnable collect) { collect.run(); return use(); }

        }

        class Later { public String toString() { return "later"; } }
        """;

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
        compiler = new InMemoryCompiler([new InMemoryCodeUnit("Kept", Source)]);
        compiler.Compile();
    }

    /// <summary>
    /// Loads the class in a class loader of its own.
    /// </summary>
    /// <returns>The class.</returns>
    static java.lang.Class Load()
    {
        var type = new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), compiler).loadClass("Kept");
        type.getField("number").setInt(null, 42);
        return type;
    }

    /// <summary>
    /// Loads the class and returns one thing that belongs to it. Nothing else holds the class.
    /// </summary>
    /// <param name="thing">What to return.</param>
    /// <returns>The thing.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static object Get(string thing)
    {
        var type = Load();
        return thing switch
        {
            "class" => type,
            "class loader" => type.getClassLoader(),
            "protection domain" => type.getProtectionDomain(),
            "instance" => type.newInstance(),
            "array" => java.lang.reflect.Array.newInstance(type, 1),
            "method" => type.getMethod("use"),
            "field" => type.getField("number"),
            "constructor" => type.getConstructor(),
            "annotation" => type.getAnnotations()[0],
            "enum constant" => type.getClassLoader().loadClass("Kept$Color").getEnumConstants()[0],
            "method handle" => MethodHandles.publicLookup().findStatic(type, "use", MethodType.methodType(typeof(string))),
            "method type" => MethodType.methodType(type),
            _ => type.getMethod(thing).invoke(null),
        };
    }

    /// <summary>
    /// Finds the class through the only thing that is left of it.
    /// </summary>
    /// <param name="thing">The thing.</param>
    /// <returns>The class, or another one of its class loader.</returns>
    static java.lang.Class FindClass(object thing) => thing switch
    {
        java.lang.Class type => type,
        java.lang.ClassLoader loader => loader.loadClass("Kept"),
        java.security.ProtectionDomain domain => domain.getClassLoader().loadClass("Kept"),
        java.lang.reflect.Member member => member.getDeclaringClass(),
        java.lang.annotation.Annotation annotation => annotation.annotationType(),
        MethodHandles.Lookup lookup => lookup.lookupClass(),
        MethodType methodType => methodType.returnType(),
        Array array => ikvm.runtime.Util.getClassFromObject(array).getComponentType(),
        _ => ikvm.runtime.Util.getClassFromObject(thing),
    };

    /// <summary>
    /// Everything stays while the test only holds the thing.
    /// </summary>
    /// <param name="thing">What the test holds.</param>
    [TestMethod]
    [DataRow("class")]
    [DataRow("class loader")]
    [DataRow("protection domain")]
    [DataRow("instance")]
    [DataRow("array")]
    [DataRow("method")]
    [DataRow("field")]
    [DataRow("constructor")]
    [DataRow("annotation")]
    [DataRow("enum constant")]
    [DataRow("method handle")]
    [DataRow("method type")]
    [DataRow("lookup")]
    [DataRow("lambda")]
    [DataRow("methodReference")]
    [DataRow("proxy")]
    [DataRow("exception")]
    public void ClassesStayWhileSomethingHoldsThem(string thing)
    {
        var o = Get(thing);
        for (int n = 0; n < 5; n++)
            Unloading.Collect();

        var result = o switch
        {
            java.util.function.Supplier supplier => supplier.get(),
            MethodHandle handle => handle.invokeWithArguments(),
            _ => FindClass(o).getClassLoader().loadClass("Kept").getMethod("use").invoke(null),
        };

        result.Should().Be("42 later");
    }

    /// <summary>
    /// Everything stays while a method runs that nothing refers to any more.
    /// </summary>
    [TestMethod]
    public void ClassesStayWhileTheirCodeRuns()
    {
        var collect = ikvm.runtime.Delegates.toRunnable(() =>
        {
            for (int n = 0; n < 5; n++)
                Unloading.Collect();
        });

        Load().getMethod("run", typeof(java.lang.Runnable)).invoke(null, collect).Should().Be("42 later");
    }

}
