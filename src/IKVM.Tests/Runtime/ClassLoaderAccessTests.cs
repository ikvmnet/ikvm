using System;
using System.Reflection;
using System.Reflection.Emit;

using FluentAssertions;

using IKVM.Attributes;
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

        /// <summary>
        /// A public class whose members have a package-private class in their signatures.
        /// </summary>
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

        /// <summary>
        /// A class of another package that uses these members, one in each method.
        /// </summary>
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

        /// <summary>
        /// Has these two classes.
        /// </summary>
        static readonly Lazy<InMemoryCompiler> compiler = new(() =>
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("p.Base", BaseSource), new InMemoryCodeUnit("q.Sub", SubSource)]);
            c.Compile();
            return c;
        });

        /// <summary>
        /// The types in the signature of a member don't have to be accessible to a class that uses the member.
        /// </summary>
        /// <param name="name">The method that uses the member.</param>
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

        /// <summary>
        /// A class that no class loader finds in the tests that use it.
        /// </summary>
        const string MissingSource = """
            package p;

            public class Missing {

            }
            """;

        /// <summary>
        /// A class and an interface whose members have the class Missing in their signatures.
        /// </summary>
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

        /// <summary>
        /// A class of another package that extends both and overrides methods with the class Missing.
        /// </summary>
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

        /// <summary>
        /// A class that uses these members, one in each method.
        /// </summary>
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
        /// <param name="package">The package of the parent class.</param>
        /// <returns>The compiler that has the classes.</returns>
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

        /// <summary>
        /// Has the classes that use the class Missing.
        /// </summary>
        static readonly Lazy<InMemoryCompiler> compilerWithMissing = new(() => CompileWithMissing("p"));

        /// <summary>
        /// Has the same classes, but the parent class and its interface are in another package and in the system class loader.
        /// </summary>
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
        /// <param name="name">The method that uses the member.</param>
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
        /// <param name="name">The method that uses the member.</param>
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

        /// <summary>
        /// An interface with methods that have the class Value of another package in their signatures.
        /// </summary>
        const string InterfaceSource = """
            package b;

            import a.Value;

            public interface Interface {

                Value get();

                String put(Value v);

                default String defaultMethod(Value v) { return "default " + v; }

            }
            """;

        /// <summary>
        /// A class with every kind of member that can have the class Value in its signature.
        /// </summary>
        const string MemberSource = """
            package b;

            import a.*;

            public class Member implements Interface {

                public static Value staticField = new Value();

                public Value field = new Value();

                public Member() { }

                public Member(Value v) { field = v; }

                public static Value make() { return new Value(); }

                public static String take(Value v) { return "took " + v; }

                public static Value[] makeArray() { return new Value[] { new Value() }; }

                public static String takeArray(Value[] a) { return "took " + a[0]; }

                public Value get() { return field; }

                public String put(Value v) { return "put " + v; }

                public Missing missing(Missing m) { return m; }

            }
            """;

        /// <summary>
        /// A class of a third package that inherits these members, and calls some of them with super.
        /// </summary>
        const string SubclassSource = """
            package c;

            public class Subclass extends b.Member {

                Subclass() { super(null); }

                String callSuper() { return super.put(super.get()); }

            }
            """;

        /// <summary>
        /// Compiles a class that evaluates an expression and doesn't name the class Value, and the classes it can use.
        /// </summary>
        /// <param name="package">The package of the class.</param>
        /// <param name="expression">The Java expression, which can use the classes of the package b.</param>
        /// <returns>The compiled classes. The class is called User, and its method 'use' returns the value as text.</returns>
        static InMemoryCompiler CompileUser(string package, string expression)
        {
            var c = new InMemoryCompiler([
                new InMemoryCodeUnit("a.Value", "package a; public class Value { public String toString() { return \"value\"; } }"),
                new InMemoryCodeUnit("a.Missing", "package a; public class Missing { }"),
                new InMemoryCodeUnit("b.Interface", InterfaceSource),
                new InMemoryCodeUnit("b.Member", MemberSource),
                new InMemoryCodeUnit("c.Subclass", SubclassSource),
                new InMemoryCodeUnit("c.Getter", "package c; public interface Getter { a.Value get(); }"),
                new InMemoryCodeUnit("c.Implementation", "package c; public class Implementation extends b.Member implements Getter { }"),
                new InMemoryCodeUnit("c.Override", "package c; public class Override extends b.Member { public a.Missing missing(a.Missing m) { return m; } }"),
                new InMemoryCodeUnit(package + ".User", $"package {package}; import b.*; public class User {{ public static String use() {{ return \"\" + ({expression}); }} }}"),
            ]);

            c.Compile();
            return c;
        }

        /// <summary>
        /// A class can use a member whose signature has a class of a third class loader, although it never names that class.
        /// </summary>
        /// <param name="expression">What the class does with the member.</param>
        /// <param name="expected">The value of the expression as text.</param>
        [TestMethod]
        [DataRow("Member.take(Member.make())", "took value")]
        [DataRow("Member.take(null)", "took null")]
        [DataRow("Member.takeArray(Member.makeArray())", "took value")]
        [DataRow("Member.staticField", "value")]
        [DataRow("new Member().field = Member.staticField", "value")]
        [DataRow("new Member(null).field", "null")]
        [DataRow("new Member().put(new Member().get())", "put value")]
        [DataRow("((Interface)new Member()).put(null)", "put null")]
        [DataRow("((Interface)new Member()).defaultMethod(null)", "default null")]
        [DataRow("((java.util.function.Supplier<?>)Member::make).get()", "value")]
        [DataRow("new Subclass() != null", "true")]
        [DataRow("new Subclass().put(null)", "put null")]
        [DataRow("new Subclass().callSuper()", "put null")]
        public void CanUseMemberWithTypeOfThirdClassLoaderInSignature(string expression, string expected)
        {
            var loader = CompiledClassLoader.CreateChain(CompileUser("c", expression), "a.Value", "b.", "c.");
            loader.loadClass("c.User").getMethod("use").invoke(null).Should().Be(expected);
        }

        /// <summary>
        /// Finds the classes of its parent, except for those of one package.
        /// </summary>
        class HidingClassLoader(java.lang.ClassLoader parent, string prefix) : java.lang.ClassLoader(parent)
        {

            /// <inheritdoc />
            protected override java.lang.Class loadClass(string name, bool resolve)
            {
                if (name.StartsWith(prefix, StringComparison.Ordinal))
                    throw new java.lang.ClassNotFoundException(name);

                return base.loadClass(name, resolve);
            }

        }

        /// <summary>
        /// A class can use such a member even if its own class loader doesn't find the class in the signature.
        /// </summary>
        /// <param name="expression">What the class does with the member.</param>
        /// <param name="expected">The value of the expression as text.</param>
        [TestMethod]
        [DataRow("Member.take(null)", "took null")]
        [DataRow("Member.staticField", "value")]
        [DataRow("((Getter)new Implementation()).get()", "value")]
        public void CanUseMemberWithTypeInSignatureThatIsNotVisible(string expression, string expected)
        {
            var c = CompileUser("c", expression);
            var parent = new HidingClassLoader(CompiledClassLoader.CreateChain(c, "a.Value", "b."), "a.");
            new CompiledClassLoader(parent, c, "c.").loadClass("c.User").getMethod("use").invoke(null).Should().Be(expected);
        }

        /// <summary>
        /// A class can use a method with a class that doesn't exist if the method overrides one of a third class loader.
        /// </summary>
        [TestMethod]
        public void CanUseOverrideWithMissingTypeInSignature()
        {
            var loader = CompiledClassLoader.CreateChain(CompileUser("d", "new c.Override().missing(null)"), "a.Value", "b.", "c.", "d.");
            loader.loadClass("d.User").getMethod("use").invoke(null).Should().Be("null");
        }

        /// <summary>
        /// A class that stays can use the run-time classes of a compiled library with one of IKVM's class loaders.
        /// </summary>
        /// <param name="classLoader">The class loader that the library asks for with an attribute.</param>
        [TestMethod]
        [DataRow(typeof(ikvm.runtime.AppDomainAssemblyClassLoader))]
        [DataRow(typeof(ikvm.runtime.ClassPathAssemblyClassLoader))]
        public void CanUseRunTimeClassOfCompiledLibrary(Type classLoader)
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("library.Base", "package library; public class Base { }")]);
            c.Compile();

            var attribute = new CustomAttributeBuilder(typeof(CustomAssemblyClassLoaderAttribute).GetConstructor([typeof(Type)]), [classLoader]);
            var library = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(classLoader.Name), AssemblyBuilderAccess.Run, [attribute]);
            var type = CompiledClassLoader.Define(ikvm.runtime.AssemblyClassLoader.getAssemblyClassLoader(library), c, "library.Base").newInstance().GetType();

            // .NET doesn't let an assembly that stays refer to a class that can be unloaded
            var module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName("application"), AssemblyBuilderAccess.Run).DefineDynamicModule("application");
            module.DefineType("Subclass", TypeAttributes.Public, type).CreateType().BaseType.Should().Be(type);
        }

    }

}
