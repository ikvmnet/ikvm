using System;

using IKVM.Java.Tests.Util;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Defines the classes a compiler has compiled. Every instance has its own copies of them.
    /// </summary>
    class CompiledClassLoader : java.lang.ClassLoader
    {

        /// <summary>
        /// Has the classes.
        /// </summary>
        readonly InMemoryCompiler compiler;

        /// <summary>
        /// Start of the names of the classes to define.
        /// </summary>
        readonly string prefix;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="parent">The parent class loader.</param>
        /// <param name="compiler">Has the classes.</param>
        /// <param name="prefix">Start of the names of the classes to define. The others are not found.</param>
        public CompiledClassLoader(java.lang.ClassLoader parent, InMemoryCompiler compiler, string prefix = "") :
            base(parent)
        {
            this.compiler = compiler ?? throw new ArgumentNullException(nameof(compiler));
            this.prefix = prefix ?? throw new ArgumentNullException(nameof(prefix));
        }

        /// <summary>
        /// Makes class loaders of which each is the parent of the next one.
        /// </summary>
        /// <param name="compiler">Has the classes.</param>
        /// <param name="prefixes">Start of the names of the classes to define, for each class loader.</param>
        /// <returns>The last class loader.</returns>
        public static java.lang.ClassLoader CreateChain(InMemoryCompiler compiler, params string[] prefixes)
        {
            var loader = getSystemClassLoader();
            foreach (var prefix in prefixes)
                loader = new CompiledClassLoader(loader, compiler, prefix);

            return loader;
        }

        /// <summary>
        /// Defines a class in the system class loader, as if it came from the class path. It stays for good.
        /// </summary>
        /// <param name="compiler">Has the class.</param>
        /// <param name="name">The name of the class.</param>
        /// <returns>The class.</returns>
        public static java.lang.Class DefineInSystemClassLoader(InMemoryCompiler compiler, string name)
        {
            return Define(getSystemClassLoader(), compiler, name);
        }

        /// <summary>
        /// Defines a class in any class loader.
        /// </summary>
        /// <param name="loader">The class loader.</param>
        /// <param name="compiler">Has the class.</param>
        /// <param name="name">The name of the class.</param>
        /// <returns>The class.</returns>
        public static java.lang.Class Define(java.lang.ClassLoader loader, InMemoryCompiler compiler, string name)
        {
            var f = ((java.lang.Class)typeof(sun.misc.Unsafe)).getDeclaredField("theUnsafe");
            f.setAccessible(true);

            var b = compiler.GetClassBytes(name);
            return ((sun.misc.Unsafe)f.get(null)).defineClass(name, b, 0, b.Length, loader, null);
        }

        /// <inheritdoc />
        protected override java.lang.Class findClass(string name)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal) == false)
                throw new java.lang.ClassNotFoundException(name);

            var b = compiler.GetClassBytes(name);
            return defineClass(name, b, 0, b.Length);
        }

    }

}
