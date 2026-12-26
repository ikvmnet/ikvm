using System;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Tests what a class can use of a class that another class loader has defined.
    /// </summary>
    [TestClass]
    public class ClassLoaderAccessTests
    {

        const string BaseSource = """
            package p;

            public class Base {

                static class Hidden {
                    public String toString() { return "hidden"; }
                }

                public Hidden field = new Hidden();

                protected Base() { }

                protected Base(Hidden h) { field = h; }

                protected Hidden get() { return field; }

                public static Hidden check(Hidden h) { return h != null ? h : new Hidden(); }

            }
            """;

        const string SubSource = """
            package q;

            public class Sub extends p.Base {

                Sub() { }

                Sub(int i) { super(check(null)); }

                public static Object constructor() { return new Sub(0).field; }

                public static Object field() { return new Sub().field; }

                public static Object method() { return new Sub().get(); }

                public static Object staticMethod() { return check(null); }

                public static Object argument() { return check(new Sub().field); }

            }
            """;

        static readonly Lazy<InMemoryCompiler> compiler = new(() =>
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("p.Base", BaseSource), new InMemoryCodeUnit("q.Sub", SubSource)]);
            c.Compile();
            return c;
        });

        /// <summary>
        /// The types in the signature of a member don't have to be accessible to a class that uses the member.
        /// </summary>
        /// <param name="name"></param>
        [TestMethod]
        [DataRow("constructor")]
        [DataRow("field")]
        [DataRow("method")]
        [DataRow("staticMethod")]
        [DataRow("argument")]
        public void CanUseMemberWithInaccessibleTypeInSignature(string name)
        {
            var parent = new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), compiler.Value, "p.");
            var child = new CompiledClassLoader(parent, compiler.Value, "q.");
            var c = child.loadClass("q.Sub");
            c.getClassLoader().Should().BeSameAs(child);
            c.getSuperclass().getClassLoader().Should().BeSameAs(parent);

            c.getMethod(name).invoke(null).ToString().Should().Be("hidden");
        }

        const string MissingSource = """
            package p;

            public class Missing {

            }
            """;

        const string ParentSource = """
            package p;

            public class Parent {

                public interface Interface {

                    Missing abstractMethod(Missing m);

                    default Missing defaultMethod(Missing m) { return abstractMethod(m); }

                }

                public Missing field;

                public Missing[] array;

                protected Missing method(Missing m) { return m; }

                public boolean call() { return method(null) == null; }

                public static Missing staticMethod(Missing m, Missing[] a) { return m; }

            }
            """;

        const string ChildSource = """
            package q;

            import p.Missing;
            import p.Parent;

            public class Child extends Parent implements Parent.Interface {

                boolean called;

                protected Missing method(Missing m) {
                    called = true;
                    return super.method(m);
                }

                public Missing abstractMethod(Missing m) {
                    called = true;
                    return m;
                }

            }
            """;

        const string UserSource = """
            package q;

            import p.Parent;

            public class User {

                public static boolean field() { return new Child().field == null; }

                public static boolean array() { return new Child().array == null; }

                public static boolean staticMethod() { return Child.staticMethod(null, null) == null; }

                public static boolean method() {
                    Child c = new Child();
                    return c.call() && c.called;
                }

                public static boolean abstractMethod() {
                    Child c = new Child();
                    return ((Parent.Interface)c).abstractMethod(null) == null && c.called;
                }

                public static boolean defaultMethod() {
                    Child c = new Child();
                    return c.defaultMethod(null) == null && c.called;
                }

            }
            """;

        /// <summary>
        /// Compiles the classes that use the class Missing. The package of the parent class can have another name.
        /// </summary>
        /// <param name="package"></param>
        /// <returns></returns>
        static InMemoryCompiler CompileWithMissing(string package)
        {
            var c = new InMemoryCompiler([
                new InMemoryCodeUnit(package + ".Missing", MissingSource.Replace("package p;", "package " + package + ";")),
                new InMemoryCodeUnit(package + ".Parent", ParentSource.Replace("package p;", "package " + package + ";")),
                new InMemoryCodeUnit("q.Child", ChildSource.Replace("import p.", "import " + package + ".")),
                new InMemoryCodeUnit("q.User", UserSource.Replace("import p.", "import " + package + ".")),
            ]);

            c.Compile();
            return c;
        }

        static readonly Lazy<InMemoryCompiler> compilerWithMissing = new(() => CompileWithMissing("p"));

        static readonly Lazy<InMemoryCompiler> compilerWithMissingInSystemClassLoader = new(() =>
        {
            var c = CompileWithMissing("system");
            CompiledClassLoader.DefineInSystemClassLoader(c, "system.Parent$Interface");
            CompiledClassLoader.DefineInSystemClassLoader(c, "system.Parent");
            return c;
        });

        /// <summary>
        /// A member can be used although a class in its signature doesn't exist, as long as nobody needs that class.
        /// </summary>
        /// <param name="name"></param>
        [TestMethod]
        [DataRow("field")]
        [DataRow("array")]
        [DataRow("staticMethod")]
        [DataRow("method")]
        [DataRow("abstractMethod")]
        [DataRow("defaultMethod")]
        public void CanUseMemberWithMissingTypeInSignature(string name)
        {
            var parent = new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), compilerWithMissing.Value, "p.Parent");
            var child = new CompiledClassLoader(parent, compilerWithMissing.Value, "q.");
            child.loadClass("q.Child").getSuperclass().getClassLoader().Should().BeSameAs(parent);
            child.loadClass("q.User").getMethod(name).invoke(null).Should().Be(java.lang.Boolean.TRUE);
        }

        /// <summary>
        /// The class that has the member is in an assembly that can't refer to the one with the class that uses it.
        /// </summary>
        /// <param name="name"></param>
        [TestMethod]
        [DataRow("field")]
        [DataRow("array")]
        [DataRow("staticMethod")]
        [DataRow("method")]
        [DataRow("abstractMethod")]
        [DataRow("defaultMethod")]
        public void CanUseMemberOfSystemClassLoaderWithMissingTypeInSignature(string name)
        {
            var parent = java.lang.ClassLoader.getSystemClassLoader();
            var child = new CompiledClassLoader(parent, compilerWithMissingInSystemClassLoader.Value, "q.");
            child.loadClass("q.Child").getSuperclass().getClassLoader().Should().BeSameAs(parent);
            child.loadClass("q.User").getMethod(name).invoke(null).Should().Be(java.lang.Boolean.TRUE);
        }

    }

}
