using System;
using System.Collections.Concurrent;
using System.Reflection;

using IKVM.Runtime;
using IKVM.Runtime.Syntax;

namespace IKVM.Runtime.Vfs
{

    /// <summary>
    /// Represents a virtual directory for Java classes form an assembly.
    /// </summary>
    internal sealed class VfsAssemblyClassDirectory : VfsDirectory
    {

        readonly Assembly assembly;
        readonly JavaPackageName package;
        readonly VfsAssemblyClassIndex index;
        readonly ConcurrentDictionary<string, VfsEntry> cache = new();

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="context"></param>
        /// <param name="assembly"></param>
        /// <param name="package"></param>
        /// <exception cref="ArgumentNullException"></exception>
        public VfsAssemblyClassDirectory(VfsContext context, Assembly assembly, JavaPackageName package) :
            this(context, assembly, package, new VfsAssemblyClassIndex(context, assembly))
        {

        }

        /// <summary>
        /// Initializes a new instance that shares the index of another directory of the same assembly.
        /// </summary>
        /// <param name="context"></param>
        /// <param name="assembly"></param>
        /// <param name="package"></param>
        /// <param name="index"></param>
        /// <exception cref="ArgumentNullException"></exception>
        VfsAssemblyClassDirectory(VfsContext context, Assembly assembly, JavaPackageName package, VfsAssemblyClassIndex index) :
            base(context)
        {
            this.assembly = assembly ?? throw new ArgumentNullException(nameof(assembly));
            this.package = package;
            this.index = index ?? throw new ArgumentNullException(nameof(index));
        }

        /// <summary>
        /// Gets the entry corresponding to the specified name.
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public override VfsEntry GetEntry(string name)
        {
            if (cache.TryGetValue(name, out var entry))
                return entry;

            // a package that does not exist is not remembered, because it can turn up later
            entry = CreateEntry(name);
            if (entry is null && IsClassFile(name) == false)
                return null;

            return cache.GetOrAdd(name, entry);
        }

        /// <summary>
        /// Returns <c>true</c> if the name is that of a class file, and <c>false</c> if it is that of a package.
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        static bool IsClassFile(string name) => name.EndsWith(".class", StringComparison.Ordinal);

        /// <summary>
        /// Creates a new entry for the specified name.
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        VfsEntry CreateEntry(string name)
        {
            if (IsClassFile(name))
                return GetClassEntry(new JavaTypeName(package, new JavaUnqualifiedTypeName(name.Substring(0, name.Length - ".class".Length))));
            else
                return GetPackageEntry(new JavaPackageName(package, name));
        }

        /// <summary>
        /// Attempts to load the type information for the class name.
        /// </summary>
        /// <param name="className"></param>
        /// <returns></returns>
        RuntimeJavaType TryLoadType(JavaTypeName className)
        {
#if FIRST_PASS || IMPORTER || EXPORTER
            throw new NotImplementedException();
#else
            var acl = Context.Context.AssemblyClassLoaderFactory.FromAssembly(assembly);

            try
            {
                return acl.TryLoadClassByName(className);
            }
            catch
            {

            }

            return null;
#endif
        }

        /// <summary>
        /// Attempts to get an entry for the specified class.
        /// </summary>
        /// <param name="className"></param>
        /// <returns></returns>
        /// <exception cref="NotImplementedException"></exception>
        VfsEntry GetClassEntry(JavaTypeName className)
        {
            return TryLoadType(className) is RuntimeJavaType tw && !tw.IsArray ? new VfsAssemblyClassFile(Context, tw) : null;
        }

        /// <summary>
        /// Attempts to get an entry for the specified package.
        /// </summary>
        /// <param name="packageName"></param>
        /// <returns></returns>
        VfsEntry GetPackageEntry(JavaPackageName packageName)
        {
            return index.Contains(packageName) ? new VfsAssemblyClassDirectory(Context, assembly, packageName, index) : null;
        }

        /// <summary>
        /// Lists the items within the package.
        /// </summary>
        /// <returns></returns>
        public override string[] List() => index.List(package);

    }

}
