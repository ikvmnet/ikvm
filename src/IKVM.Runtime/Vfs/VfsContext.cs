using System;
using System.Collections.Generic;
using System.Reflection;

namespace IKVM.Runtime.Vfs
{

    /// <summary>
    /// Provides information to the VFS about the environment.
    /// </summary>
    internal abstract class VfsContext
    {

        /// <summary>
        /// Gets the runtime context that hosts the VFS.
        /// </summary>
        public abstract RuntimeContext Context { get; }

        /// <summary>
        /// Gets all of the assemblies known by the VFS.
        /// </summary>
        /// <returns></returns>
        public abstract IEnumerable<AssemblyName> GetAssemblyNames();

        /// <summary>
        /// Gets an assembly by name.
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public abstract Assembly GetAssembly(AssemblyName name);

        /// <summary>
        /// Gets an assembly by MVID.
        /// </summary>
        /// <param name="mvid"></param>
        /// <returns></returns>
        public virtual Assembly GetAssembly(Guid mvid)
        {
            foreach (var name in GetAssemblyNames())
                if (GetAssembly(name) is Assembly assembly)
                    if (assembly.ManifestModule.ModuleVersionId == mvid && assembly.IsDynamic == false)
                        return assembly;

            return null;
        }

        /// <summary>
        /// Gets the name of the directory that holds the assemblies of this context, or <c>null</c> if they are at the top level.
        /// </summary>
        public virtual string DirectoryName => null;

        /// <summary>
        /// Gets the context that provides the given assembly to the VFS. This is a different one if the assembly is in the directory of another context.
        /// </summary>
        /// <param name="assembly"></param>
        /// <returns></returns>
        public virtual VfsContext GetAssemblyContext(Assembly assembly) => this;

        /// <summary>
        /// Gets the directory that holds the assemblies of another context, or <c>null</c> if there is none with the given name.
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public virtual VfsDirectory GetContextDirectory(string name) => null;

    }

}
