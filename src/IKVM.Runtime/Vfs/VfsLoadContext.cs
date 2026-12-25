#if NETFRAMEWORK == false

using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;

namespace IKVM.Runtime.Vfs
{

    /// <summary>
    /// Provides the assemblies of a load context other than the one that IKVM is in to the VFS.
    /// </summary>
    internal sealed class VfsLoadContext : VfsContext
    {

        readonly RuntimeContext context;
        readonly string directoryName;
        readonly VfsAssemblyDirectory directory;

        /// <summary>
        /// Refers to the load context without keeping it from being unloaded. This has to track resurrection: a load context that nobody refers to is finalized,
        /// but it goes on to exist as long as anything from its assemblies is in use.
        /// </summary>
        readonly WeakReference<AssemblyLoadContext> loadContext;

        /// <summary>
        /// Initializes a new instance.
        /// </summary>
        /// <param name="context"></param>
        /// <param name="loadContext"></param>
        /// <param name="directoryName"></param>
        /// <exception cref="ArgumentNullException"></exception>
        public VfsLoadContext(RuntimeContext context, AssemblyLoadContext loadContext, string directoryName)
        {
            if (loadContext is null)
                throw new ArgumentNullException(nameof(loadContext));

            this.context = context ?? throw new ArgumentNullException(nameof(context));
            this.loadContext = new WeakReference<AssemblyLoadContext>(loadContext, trackResurrection: true);
            this.directoryName = directoryName ?? throw new ArgumentNullException(nameof(directoryName));
            this.directory = new VfsAssemblyDirectory(this);
        }

        /// <inheritdoc />
        public override RuntimeContext Context => context;

        /// <inheritdoc />
        public override string DirectoryName => directoryName;

        /// <summary>
        /// Gets the load context, or <c>null</c> if it is gone.
        /// </summary>
        public AssemblyLoadContext LoadContext => loadContext.TryGetTarget(out var target) ? target : null;

        /// <summary>
        /// Gets the directory that holds the assemblies of the load context.
        /// </summary>
        public VfsAssemblyDirectory Directory => directory;

        /// <summary>
        /// Gets the assemblies that the load context has loaded. Dynamic ones are left out, because they have no directory, but can have the name of another one.
        /// </summary>
        /// <returns></returns>
        IEnumerable<Assembly> GetAssemblies() => LoadContext?.Assemblies.Where(i => i.IsDynamic == false) ?? [];

        /// <inheritdoc />
        public override IEnumerable<AssemblyName> GetAssemblyNames() => GetAssemblies().Select(i => i.GetName());

        /// <inheritdoc />
        public override Assembly GetAssembly(AssemblyName name) => GetAssemblies().FirstOrDefault(i => VfsRuntimeContext.IsMatch(i.GetName(), name));

        /// <inheritdoc />
        public override Assembly GetAssembly(Guid mvid) => GetAssemblies().FirstOrDefault(i => i.ManifestModule.ModuleVersionId == mvid);

    }

}

#endif
