using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

#if NETCOREAPP3_1_OR_GREATER
using System.Runtime.Loader;

using Microsoft.Extensions.DependencyModel;
#endif

namespace IKVM.Runtime.Vfs
{

    /// <summary>
    /// Provides information to the VFS based on the current runtime environment.
    /// </summary>
    internal class VfsRuntimeContext : VfsContext
    {

        readonly RuntimeContext context;

#if NETFRAMEWORK == false

        /// <summary>
        /// Start of the name of each directory that holds the assemblies of another load context, which a number follows. The name of an assembly's directory
        /// cannot start like this, because an underscore in the name of the assembly is escaped.
        /// </summary>
        const string ContextDirectoryPrefix = "_context";

        /// <summary>
        /// What provides the assemblies of the other load contexts. Each entry refers weakly to its load context, and does not keep it from being unloaded.
        /// </summary>
        /// <remarks>
        /// This cannot be a ConditionalWeakTable with the load contexts as keys: a load context that nobody refers to is finalized, although its assemblies can
        /// still be in use, and everything that only the table refers to is finalized with it.
        /// </remarks>
        readonly List<VfsLoadContext> loadContexts = new();

        /// <summary>
        /// Number of the last load context that got a directory. No number is used again, so that a path never leads to a later load context.
        /// </summary>
        int lastLoadContextNumber;

#endif

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="context"></param>
        public VfsRuntimeContext(RuntimeContext context)
        {
            this.context = context ?? throw new ArgumentNullException(nameof(context));
        }

        /// <summary>
        /// Gets the <see cref="RuntimeContext"/> that hosts this VFS context.
        /// </summary>
        public override RuntimeContext Context => context;

        /// <summary>
        /// Gets the assembly known by the given name.
        /// </summary>
        /// <returns></returns>
        public override Assembly GetAssembly(AssemblyName name)
        {
            try
            {
#if NETFRAMEWORK
                // a dynamic assembly has no directory, and there can be one for each class loader
                return AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(i => i.IsDynamic == false && IsMatch(i.GetName(), name)) ?? Assembly.Load(name);
#else
                return LoadContext.LoadFromAssemblyName(name);
#endif
            }
            catch
            {
                return null;
            }
        }

        /// <inheritdoc />
        public override Assembly GetAssembly(Guid mvid)
        {
#if NETFRAMEWORK
            var assemblies = AppDomain.CurrentDomain.GetAssemblies();
#else
            var assemblies = LoadContext.Assemblies;
#endif

            // a dynamic assembly has no directory, and there can be one for each class loader
            return assemblies.FirstOrDefault(i => i.IsDynamic == false && i.ManifestModule.ModuleVersionId == mvid);
        }

#if NETFRAMEWORK == false

        /// <summary>
        /// Gets the load context that IKVM is in.
        /// </summary>
        static AssemblyLoadContext LoadContext => AssemblyLoadContext.GetLoadContext(typeof(VfsRuntimeContext).Assembly);

        /// <inheritdoc />
        /// <remarks>
        /// A load context only has one assembly of each name. But a handler of the application can give it one of another load context, and that of a newer one
        /// after a plugin was loaded again.
        /// </remarks>
        public override bool IsFixed(Assembly assembly) => AssemblyLoadContext.GetLoadContext(assembly) == LoadContext;

        /// <summary>
        /// Gets the context that provides the given assembly to the VFS. Each load context other than the one that IKVM is in has a context of its own, because
        /// two load contexts can have different assemblies of the same name.
        /// </summary>
        /// <param name="assembly"></param>
        /// <returns></returns>
        public override VfsContext GetAssemblyContext(Assembly assembly)
        {
            var loadContext = AssemblyLoadContext.GetLoadContext(assembly);
            if (loadContext == null || loadContext == LoadContext)
                return this;

            // the load context of IKVM can find assemblies of others by name: those of .NET if it is not the default one, or what a handler gives it
            // assemblies without a location have a directory with their MVID, by which only those that were loaded into it are found
            if (assembly.IsDynamic == false && assembly.Location != "" && GetAssembly(assembly.GetName()) == assembly)
                return this;

            lock (loadContexts)
            {
                foreach (var i in loadContexts)
                    if (i.LoadContext == loadContext)
                        return i;

                // forget the ones that are gone
                loadContexts.RemoveAll(i => i.LoadContext == null);

                var result = new VfsLoadContext(context, loadContext, ContextDirectoryPrefix + ++lastLoadContextNumber);
                loadContexts.Add(result);
                return result;
            }
        }

        /// <inheritdoc />
        public override VfsDirectory GetContextDirectory(string name)
        {
            if (name.StartsWith(ContextDirectoryPrefix, StringComparison.Ordinal))
                lock (loadContexts)
                    foreach (var i in loadContexts)
                        if (i.DirectoryName == name && i.LoadContext != null)
                            return i.Directory;

            return null;
        }

#endif

        /// <summary>
        /// Returns <c>true</c> if the given assembly name reference the definition.
        /// </summary>
        /// <param name="reference"></param>
        /// <param name="definition"></param>
        /// <returns></returns>
        internal static bool IsMatch(AssemblyName reference, AssemblyName definition)
        {
            // match full name
            if (definition.Name != null && string.Equals(definition.Name, reference.Name, StringComparison.OrdinalIgnoreCase) == false)
                return false;

            // match version
            if (definition.Version != null && definition.Version != reference.Version)
                return false;

            // match culture
            if (definition.CultureName != null && string.Equals(definition.CultureName, reference.CultureName, StringComparison.OrdinalIgnoreCase) == false)
                return false;

            // match public key
            if (definition.GetPublicKeyToken() != null && definition.GetPublicKeyToken().AsSpan().SequenceEqual(reference.GetPublicKeyToken()) == false)
                return false;

            return true;
        }

    }

}
