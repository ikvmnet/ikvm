using System;

using IKVM.Java.Tests.Util;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Defines the classes a compiler has compiled. Every instance has its own copies of them.
    /// </summary>
    class CompiledClassLoader : java.lang.ClassLoader
    {

        readonly InMemoryCompiler compiler;
        readonly string prefix;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="parent"></param>
        /// <param name="compiler"></param>
        /// <param name="prefix">Start of the names of the classes to define. The others are not found.</param>
        public CompiledClassLoader(java.lang.ClassLoader parent, InMemoryCompiler compiler, string prefix = "") :
            base(parent)
        {
            this.compiler = compiler ?? throw new ArgumentNullException(nameof(compiler));
            this.prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
        }

        /// <summary>
        /// Defines a class in the system class loader, as if it came from the class path. It stays for good.
        /// </summary>
        /// <param name="compiler"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        public static java.lang.Class DefineInSystemClassLoader(InMemoryCompiler compiler, string name)
        {
            var f = ((java.lang.Class)typeof(sun.misc.Unsafe)).getDeclaredField("theUnsafe");
            f.setAccessible(true);

            var b = compiler.GetClassBytes(name);
            return ((sun.misc.Unsafe)f.get(null)).defineClass(name, b, 0, b.Length, getSystemClassLoader(), null);
        }

        protected override java.lang.Class findClass(string name)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal) == false)
                throw new java.lang.ClassNotFoundException(name);

            var b = compiler.GetClassBytes(name);
            return defineClass(name, b, 0, b.Length);
        }

    }

}
