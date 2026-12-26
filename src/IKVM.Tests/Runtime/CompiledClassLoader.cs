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

        protected override java.lang.Class findClass(string name)
        {
            if (name.StartsWith(prefix, StringComparison.Ordinal) == false)
                throw new java.lang.ClassNotFoundException(name);

            var b = compiler.GetClassBytes(name);
            return defineClass(name, b, 0, b.Length);
        }

    }

}
