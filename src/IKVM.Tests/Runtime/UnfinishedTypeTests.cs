using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;

using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests for classes that lead .NET to other classes which the runtime hasn't finished yet: the interface of a lambda, or a class in the signature of a call of
/// <c>MethodHandle.invoke</c>.
/// </summary>
[TestClass]
public class UnfinishedTypeTests
{

    const string ClassName = "UnfinishedTypes";

    const string Source = """
        import java.lang.invoke.*;
        import java.util.concurrent.atomic.AtomicReferenceFieldUpdater;

        public class UnfinishedTypes {

            public static class Late { }

            public static class Other {
                public static int run() { return 1; }
            }

            // finishing this interface needs Late

            public interface Source {
                int get();
                default Object late() { return new Late(); }
            }

            public static class LambdaUser {
                public static int run() { Source s = () -> 5; return s.get(); }
            }

            public static class LambdaOwner {
                public static Source source() { return () -> 5; }
                public static int run() { return 5; }
            }

            // finishing this class needs Late as well

            public static class Argument {
                Object late() { return new Late(); }
            }

            public static class InvokeUser {
                static int get(Argument a) { return 5; }
                public static int run() throws Throwable {
                    MethodHandle h = MethodHandles.lookup().findStatic(InvokeUser.class, "get", MethodType.methodType(int.class, Argument.class));
                    return (int) h.invoke((Argument) null);
                }
            }

            // classes that lead back to where they started

            public interface Shape {
                int area();
                default Solid solid(int height) { return () -> area() * height; }
            }

            public interface Solid extends Shape {
                default int half() { return area() / 2; }
            }

            public static class SubinterfaceUser {
                public static int run() { Shape s = () -> 5; return s.solid(2).half(); }
            }

            public interface Function {
                int apply(int x);
                default CheckedFunction checked() { return x -> apply(x); }
            }

            public interface CheckedFunction {
                int apply(int x) throws Exception;
                default Function unchecked() { return x -> { try { return apply(x); } catch (Exception e) { return 0; } }; }
            }

            public static class PairUser {
                public static int run() { Function f = x -> x + 1; return f.checked().unchecked().apply(4); }
            }

            public static class Base {
                static int get(Derived d) { return 5; }
                static int call(Derived d) throws Throwable {
                    MethodHandle h = MethodHandles.lookup().findStatic(Base.class, "get", MethodType.methodType(int.class, Derived.class));
                    return (int) h.invoke(d);
                }
            }

            public static class Derived extends Base { }

            public static class SubclassUser {
                public static int run() throws Throwable { return Base.call(new Derived()); }
            }

            // everything for which the runtime puts a class into this one

            interface Loader { Class<?> load(String name) throws ClassNotFoundException; }

            public static class HelperUser {
                static final ThreadLocal<Integer> LOCAL = new ThreadLocal<>();
                static final AtomicReferenceFieldUpdater<HelperUser, Integer> UPDATER = AtomicReferenceFieldUpdater.newUpdater(HelperUser.class, Integer.class, "field");
                volatile Integer field;
                static int two(Argument a) { return 2; }
                public static int run() throws Throwable {
                    HelperUser user = new HelperUser();
                    LOCAL.set((int) MethodHandles.lookup().findStatic(HelperUser.class, "two", MethodType.methodType(int.class, Argument.class)).invoke((Argument) null));
                    UPDATER.set(user, 3);
                    Loader lambda = name -> Class.forName(name);
                    Loader reference = Class::forName;
                    return lambda.load("java.lang.String") == reference.load("java.lang.String") ? LOCAL.get() + UPDATER.get(user) : 0;
                }
            }

            // every type in the signature exists already

            public static class SimpleInvokeUser {
                static int length(String s) { return s.length(); }
                public static int run() throws Throwable {
                    return (int) MethodHandles.lookup().findStatic(SimpleInvokeUser.class, "length", MethodType.methodType(int.class, String.class)).invoke("12345");
                }
            }

        }
        """;

    static InMemoryCompiler compiler;

    /// <summary>
    /// Compiles the classes.
    /// </summary>
    /// <param name="context">The context of the test run.</param>
    [ClassInitialize]
    public static void Compile(TestContext context)
    {
        compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source)]);
        compiler.Compile();
    }

    /// <summary>
    /// Gets the names of the classes that the runtime has put into a class.
    /// </summary>
    /// <param name="type">The class.</param>
    /// <returns>The names.</returns>
    static string[] GetNestedTypeNames(java.lang.Class type)
    {
        return global::ikvm.runtime.Util.getRuntimeTypeFromClass(type).GetNestedTypes(BindingFlags.NonPublic).Select(nested => nested.Name).ToArray();
    }

    /// <summary>
    /// Finishing a class can run the Java code of class loaders. Meanwhile, other threads have to be able to compile their own classes, or they and the class loader
    /// could wait for each other forever.
    /// </summary>
    /// <param name="user">The class to run.</param>
    [TestMethod]
    [DataRow("LambdaUser")]
    [DataRow("InvokeUser")]
    public void OthersCanCompileWhileTypeIsFinished(string user)
    {
        bool? compiled = null;

        void CompileOther()
        {
            var thread = new Thread(() => new CallbackClassLoader(compiler, null, null).Run($"{ClassName}$Other")) { IsBackground = true };
            thread.Start();
            compiled = thread.Join(TimeSpan.FromSeconds(20));
        }

        new CallbackClassLoader(compiler, $"{ClassName}$Late", CompileOther).Run($"{ClassName}${user}").Should().Be(5);
        compiled.Should().BeTrue("the other thread should not wait for this one");
    }

    /// <summary>
    /// The interface of a lambda can have lambdas itself, and they can lead back to the class with the first one. The same goes for classes in the signature of a call
    /// of <c>MethodHandle.invoke</c>.
    /// </summary>
    /// <param name="user">The class to run.</param>
    [TestMethod]
    [DataRow("SubinterfaceUser")]
    [DataRow("PairUser")]
    [DataRow("SubclassUser")]
    public void TypesCanLeadBackToEachOther(string user)
    {
        new CallbackClassLoader(compiler, null, null).Run($"{ClassName}${user}").Should().Be(5);
    }

    /// <summary>
    /// The class loader isn't asked for classes when .NET compiles the method with the lambda. Other threads that call the method wait then, and a class loader that
    /// waits for one of them would wait forever.
    /// </summary>
    [TestMethod]
    public void InterfaceIsFinishedBeforeLambdaIsUsed()
    {
        var asked = 0;
        var loader = new CallbackClassLoader(compiler, $"{ClassName}$Late", () => asked++);

        loader.Run($"{ClassName}$LambdaOwner").Should().Be(5);
        asked.Should().Be(1, "the class with the lambda has been used");

        loader.loadClass($"{ClassName}$LambdaOwner").getMethod("source").invoke(null).Should().NotBeNull();
        asked.Should().Be(1);
    }

    /// <summary>
    /// The class of a lambda doesn't exist yet while its interface is finished. If the lambda is used then, .NET asks for the class. Usually another thread uses it,
    /// but here the class loader does so itself.
    /// </summary>
    [TestMethod]
    public void LambdaCanBeUsedWhileInterfaceIsFinished()
    {
        CallbackClassLoader loader = null;
        int? result = null;

        void UseLambda()
        {
            // this makes the runtime ask for the same class again
            if (result == null)
            {
                result = 0;
                result = loader.Run($"{ClassName}$LambdaUser");
            }
        }

        loader = new CallbackClassLoader(compiler, $"{ClassName}$Late", UseLambda);
        loader.Run($"{ClassName}$LambdaUser").Should().Be(5);
        result.Should().Be(5);
    }

    /// <summary>
    /// If a nested type can't be created, the rest of the class still works. The code that needs the nested type gets the error. The runtime tries it earlier, and
    /// .NET only tells the reason once, so the runtime has to keep it.
    /// </summary>
    [TestMethod]
    public void OnlyUserOfBrokenNestedTypeGetsError()
    {
        // it lacks the method of the interface
        var module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("Broken"), AssemblyBuilderAccess.Run).DefineDynamicModule("module");
        var broken = module.DefineType("Broken", TypeAttributes.Class, typeof(object), [typeof(IDisposable)]);

        var loader = new CallbackClassLoader(compiler, null, null);
        var type = (RuntimeByteCodeJavaType)RuntimeJavaType.FromClass(loader.loadClass($"{ClassName}$Other"));
        type.AddNestedType("Broken", broken, []);

        loader.Run($"{ClassName}$Other").Should().Be(1);
        for (int i = 0; i < 2; i++)
            type.Invoking(t => t.CreateNestedType("Broken")).Should().Throw<TypeLoadException>().WithMessage("*Dispose*");
    }

    /// <summary>
    /// .NET has to find each class that the runtime puts into another one.
    /// </summary>
    [TestMethod]
    public void CanUseEveryKindOfNestedType()
    {
        var loader = new CallbackClassLoader(compiler, null, null);
        loader.Run($"{ClassName}$HelperUser").Should().Be(5);

        var names = GetNestedTypeNames(loader.loadClass($"{ClassName}$HelperUser"));

        foreach (var prefix in new[] { "__<ARFU>_", "__<>Anon", "__<>IndyCS", "__<>InvokeCache", "__<>MTC", "__<CallerID>" })
            names.Should().Contain(name => name.StartsWith(prefix, StringComparison.Ordinal));

        // a class that can be unloaded keeps its thread locals as they are
        names.Any(name => name.StartsWith("__<tls>_", StringComparison.Ordinal)).Should().Be(Unloading.IsSupported == false);

        names.Should().OnlyHaveUniqueItems();
    }

    /// <summary>
    /// A call of <c>MethodHandle.invoke</c> doesn't need a class of its own if .NET knows all types in its signature.
    /// </summary>
    [TestMethod]
    public void InvokeWithFinishedTypesNeedsNoNestedType()
    {
        var loader = new CallbackClassLoader(compiler, null, null);
        loader.Run($"{ClassName}$SimpleInvokeUser").Should().Be(5);

        GetNestedTypeNames(loader.loadClass($"{ClassName}$SimpleInvokeUser")).Should().NotContain(name => name.StartsWith("__<>InvokeCache", StringComparison.Ordinal));
    }

    /// <summary>
    /// The number that makes the name of a class unique for .NET isn't part of its name in Java.
    /// </summary>
    [TestMethod]
    public void NumberOfNestedTypeIsHiddenFromJava()
    {
        var source = new CallbackClassLoader(compiler, null, null).loadClass($"{ClassName}$LambdaOwner").getMethod("source").invoke(null);

        global::ikvm.runtime.Util.getClassFromObject(source).getName().Should().MatchRegex(@"^UnfinishedTypes\$LambdaOwner\$\$Lambda\$0/[0-9]+$");
    }

}
