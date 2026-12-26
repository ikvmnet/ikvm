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

    }

}
