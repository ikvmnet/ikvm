using System;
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
        /// Gets an assembly by name.
        /// </summary>
        /// <param name="name"></param>
        /// <returns></returns>
        public abstract Assembly GetAssembly(AssemblyName name);

        /// <summary>
        /// Gets an assembly by MVID.
        /// </summary>
        /// <param name="mvid">The MVID of the assembly.</param>
        /// <returns>The assembly, or <c>null</c> if there is none.</returns>
        public abstract Assembly GetAssembly(Guid mvid);

        /// <summary>
        /// Gets whether a search for the name of an assembly that this context has found always finds it again, as long as it is loaded.
        /// </summary>
        /// <param name="assembly">The assembly.</param>
        /// <returns><c>false</c> if the next search can find another assembly with the same name.</returns>
        public virtual bool IsFixed(Assembly assembly) => true;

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
