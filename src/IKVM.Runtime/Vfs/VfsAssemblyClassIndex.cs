using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading;

using IKVM.Runtime.Syntax;

namespace IKVM.Runtime.Vfs
{

    /// <summary>
    /// Knows the Java packages of an assembly, and the names of the class files and packages within each of them.
    /// </summary>
    /// <remarks>
    /// It takes attribute lookups to work out the Java name of a type, so this goes through the types of the assembly only once, and only as far as it has to:
    /// a search for a package stops at the first type within it, and whatever is asked next goes on from there. This requires that the types of the assembly
    /// never change, which rules out dynamic assemblies.
    /// </remarks>
    internal sealed class VfsAssemblyClassIndex
    {

        readonly VfsContext _context;
        readonly Assembly _assembly;

        // the names within each package found so far, in the order of the types: a set while there are types left to read, then an array
        readonly ConcurrentDictionary<string, ICollection<string>> _packages = new();
        volatile Type[] _types;
        volatile int _next;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="context"></param>
        /// <param name="assembly"></param>
        /// <exception cref="ArgumentNullException"></exception>
        public VfsAssemblyClassIndex(VfsContext context, Assembly assembly)
        {
            _context = context ?? throw new ArgumentNullException(nameof(context));
            _assembly = assembly ?? throw new ArgumentNullException(nameof(assembly));
        }

        /// <summary>
        /// Returns <c>true</c> if the assembly has a class file in the package, or in any package below it.
        /// </summary>
        /// <param name="package"></param>
        /// <returns></returns>
        public bool Contains(string package)
        {
            do
            {
                if (_packages.ContainsKey(package))
                    return true;
            }
            while (ReadNextType());

            // another thread may have read the last types
            return _packages.ContainsKey(package);
        }

        /// <summary>
        /// Gets the names of the class files and packages within the package.
        /// </summary>
        /// <param name="package"></param>
        /// <returns></returns>
        public string[] List(string package)
        {
            while (ReadNextType())
                continue;

            return _packages.TryGetValue(package, out var names) ? names.ToArray() : Array.Empty<string>();
        }

        /// <summary>
        /// Adds the next type of the assembly to its package. Returns <c>false</c> if there are no more types.
        /// </summary>
        /// <returns></returns>
        bool ReadNextType()
        {
            if (_types == null)
                Interlocked.CompareExchange(ref _types, GetTypes(), null);

            var types = _types;
            var next = _next;
            if (next >= types.Length)
                return false;

            // no lock is held here, because this can load assemblies, and with that run any code
            var name = GetTypeName(types[next]);

            lock (_packages)
            {
                // another thread was faster
                if (next != _next)
                    return true;

                if (name.HasValue)
                    Add(name.Value);

                if (++_next == types.Length)
                {
                    // that was the last type, so from here on keep no more than the names
                    foreach (var package in _packages)
                        _packages[package.Key] = package.Value.ToArray();

                    _types = Type.EmptyTypes;
                }

                return true;
            }
        }

        /// <summary>
        /// Adds the class file of a type to its package.
        /// </summary>
        /// <param name="name"></param>
        void Add(JavaTypeName name)
        {
            var package = name.PackageName;
            if (_packages.TryGetValue(package, out var names) == false)
            {
                // each part of the package name is a directory within the parts before it
                var parent = JavaPackageName.Empty;
                foreach (var part in new ReadOnlySpanSeparatorEnumerator(package.Value.Span, '.'))
                {
                    _packages.GetOrAdd(parent, _ => new HashSet<string>()).Add(part.ToString());
                    parent = new JavaPackageName(parent, part.ToString());
                }

                names = _packages.GetOrAdd(package, _ => new HashSet<string>());
            }

            names.Add(name.UnqualifiedName.ToString() + ".class");
        }

        /// <summary>
        /// Gets the types of the assembly, without the ones that cannot be loaded.
        /// </summary>
        /// <returns></returns>
        Type[] GetTypes()
        {
            try
            {
                return _assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                // has a null for each type that failed to load
                return e.Types.Where(i => i != null).ToArray();
            }
            catch
            {
                return Type.EmptyTypes;
            }
        }

        /// <summary>
        /// Gets the Java name of a type, or <c>null</c> if it has no class file.
        /// </summary>
        /// <param name="type"></param>
        /// <returns></returns>
        JavaTypeName? GetTypeName(Type type)
        {
#if FIRST_PASS || IMPORTER || EXPORTER
            throw new PlatformNotSupportedException();
#else
            var name = _context.Context.AssemblyClassLoaderFactory.FromAssembly(_assembly).GetTypeNameAndType(type, out var isJavaType);
            if (name is null)
                return null;

            // annotation custom attributes are pseudo proxies and are not loadable by name (and should not exist in the file systems,
            // because proxies are, ostensibly, created on the fly)
            if (isJavaType && type.BaseType == typeof(global::ikvm.@internal.AnnotationAttributeBase) && name.Value.Value.Span.Contains(".$Proxy".AsSpan(), StringComparison.Ordinal))
                return null;

            return name;
#endif
        }

    }

}
