using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
#if NET
using System.Reflection.Metadata;
#endif
using System.Threading;

using IKVM.Runtime.Syntax;

namespace IKVM.Runtime.Vfs
{

    /// <summary>
    /// Knows the Java packages of an assembly, and the names of the class files and packages within each of them.
    /// </summary>
    /// <remarks>
    /// It takes attribute lookups to work out the Java name of a type, so this goes through the types of the assembly only once, and only as far as it has to:
    /// a search for a package stops at the first type within it, and whatever is asked next goes on from there. An assembly never loses types, but it can get
    /// more of them: when a type that could not be loaded can be loaded later, or by hot reload. Where that is possible, this looks for new types each time it
    /// is asked something, and starts over if there are any. It does not notice new types of a dynamic assembly, but those are not part of the file system.
    /// This refers to the assembly and its types, but does not keep them from being unloaded: it is only reachable through the directory of the assembly, and
    /// <see cref="VfsAssemblyDirectory"/> holds that no longer than the assembly lives.
    /// </remarks>
    internal sealed class VfsAssemblyClassIndex
    {

        /// <summary>
        /// What is known about the types that the assembly had at one time.
        /// </summary>
        sealed class Snapshot
        {

            // the names within each package found so far, in the order of the types: a set while there are types left to read, then an array
            public readonly ConcurrentDictionary<string, ICollection<string>> Packages = new();

            // how many types there were, and whether there can be more by now
            public readonly int Count;
            public readonly bool CanGrow;

            // the types and the next one to read, until all of them have been read
            public volatile Type[] Types;
            public volatile int Next;

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            /// <param name="types"></param>
            /// <param name="canGrow"></param>
            public Snapshot(Type[] types, bool canGrow)
            {
                Types = types;
                Count = types.Length;
                CanGrow = canGrow;
            }

        }

        readonly VfsContext _context;
        readonly Assembly _assembly;
        volatile Snapshot _snapshot;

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
            var snapshot = GetSnapshot();

            do
            {
                if (snapshot.Packages.ContainsKey(package))
                    return true;
            }
            while (ReadNextType(snapshot));

            // another thread may have read the last types
            return snapshot.Packages.ContainsKey(package);
        }

        /// <summary>
        /// Gets the names of the class files and packages within the package.
        /// </summary>
        /// <param name="package"></param>
        /// <returns></returns>
        public string[] List(string package)
        {
            var snapshot = GetSnapshot();

            while (ReadNextType(snapshot))
                continue;

            return snapshot.Packages.TryGetValue(package, out var names) ? names.ToArray() : Array.Empty<string>();
        }

        /// <summary>
        /// Gets the snapshot to answer from, which is a new one if the assembly has more types by now.
        /// </summary>
        /// <returns></returns>
        Snapshot GetSnapshot()
        {
            while (true)
            {
                var snapshot = _snapshot;
                if (snapshot != null && snapshot.CanGrow == false)
                    return snapshot;

                // types are never removed, so there are new ones only if there are more
                var types = GetTypes(out var canGrow);
                if (snapshot != null && snapshot.Count >= types.Length)
                    return snapshot;

                var created = new Snapshot(types, canGrow);
                if (Interlocked.CompareExchange(ref _snapshot, created, snapshot) == snapshot)
                    return created;
            }
        }

        /// <summary>
        /// Adds the next type of the snapshot to its package. Returns <c>false</c> if there are no more types.
        /// </summary>
        /// <param name="snapshot"></param>
        /// <returns></returns>
        bool ReadNextType(Snapshot snapshot)
        {
            var types = snapshot.Types;
            var next = snapshot.Next;
            if (next >= types.Length)
                return false;

            // no lock is held here, because this can load assemblies, and with that run any code
            var name = GetTypeName(types[next]);

            lock (snapshot)
            {
                // another thread was faster
                if (next != snapshot.Next)
                    return true;

                if (name.HasValue)
                    Add(snapshot.Packages, name.Value);

                if (++snapshot.Next == types.Length)
                {
                    // that was the last type, so from here on keep no more than the names
                    foreach (var package in snapshot.Packages)
                        snapshot.Packages[package.Key] = package.Value.ToArray();

                    snapshot.Types = Type.EmptyTypes;
                }

                return true;
            }
        }

        /// <summary>
        /// Adds the class file of a type to its package.
        /// </summary>
        /// <param name="packages"></param>
        /// <param name="name"></param>
        static void Add(ConcurrentDictionary<string, ICollection<string>> packages, JavaTypeName name)
        {
            var package = name.PackageName;
            if (packages.TryGetValue(package, out var names) == false)
            {
                // each part of the package name is a directory within the parts before it
                var parent = JavaPackageName.Empty;
                foreach (var part in new ReadOnlySpanSeparatorEnumerator(package.Value.Span, '.'))
                {
                    packages.GetOrAdd(parent, _ => new HashSet<string>()).Add(part.ToString());
                    parent = new JavaPackageName(parent, part.ToString());
                }

                names = packages.GetOrAdd(package, _ => new HashSet<string>());
            }

            names.Add(name.UnqualifiedName.ToString() + ".class");
        }

        /// <summary>
        /// Gets the types of the assembly, without the ones that cannot be loaded.
        /// </summary>
        /// <param name="canGrow">Whether there can be more types later.</param>
        /// <returns></returns>
        Type[] GetTypes(out bool canGrow)
        {
            try
            {
#if NET
                canGrow = MetadataUpdater.IsSupported;
#else
                canGrow = false;
#endif
                return _assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException e)
            {
                // has a null for each type that failed to load
                canGrow = true;
                return e.Types.Where(i => i != null).ToArray();
            }
            catch
            {
                canGrow = true;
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
