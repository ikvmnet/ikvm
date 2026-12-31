#if !IMPORTER

using System;
using System.Reflection.Emit;
using System.Runtime.ExceptionServices;
using System.Threading;

namespace IKVM.Runtime;

partial class RuntimeByteCodeJavaType
{

    /// <summary>
    /// A class that the runtime puts into one that it compiles, for example for a lambda.
    /// </summary>
    /// <param name="name">The name of the class.</param>
    /// <param name="builder">The builder of the class.</param>
    /// <param name="requiredTypes">The types that .NET needs to create the class, as far as they can be unfinished.</param>
    sealed class NestedType(string name, TypeBuilder builder, RuntimeJavaType[] requiredTypes)
    {

        /// <summary>
        /// The error of the first attempt to create the class that failed.
        /// </summary>
        ExceptionDispatchInfo firstError;

        /// <summary>
        /// Creates the class, unless that has been done already. The class around it has to be finished.
        /// </summary>
        /// <remarks>
        /// While .NET creates a class, it holds the lock of the module, and it asks for the required types that are unfinished. But finishing a type takes other
        /// locks, and it can run the Java code of class loaders. So this finishes them first, without a lock.
        /// </remarks>
        internal void Create()
        {
            try
            {
                foreach (var type in requiredTypes)
                    if (type.IsUnloadable == false)
                        type.Finish();

                Type created;

                try
                {
                    // create the class in the finally to avoid Thread.Abort interrupting the thread
                }
                finally
                {
                    // returns the class if another thread was faster, and null if that has failed before
                    created = ReflectUtil.CreateType(builder);
                }

                if (created == null)
                    throw new InternalException($"Could not create class {name}.");
            }
            catch (Exception e) when (e is not ThreadAbortException)
            {
                // the next attempt often fails with another error, which says nothing about the cause
                firstError ??= ExceptionDispatchInfo.Capture(e);
                firstError.Throw();
            }
        }

    }

}

#endif
