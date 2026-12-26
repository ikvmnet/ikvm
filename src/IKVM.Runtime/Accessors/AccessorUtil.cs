using System;
using System.Threading;

namespace IKVM.Runtime.Accessors
{

    static class AccessorUtil
    {

        [ThreadStatic]
        static bool resolveOnly;

        /// <summary>
        /// When set on the current thread, building an accessor's delegate throws <see cref="AccessorResolvedException"/>
        /// instead of returning it, and the delegate is not cached. This lets a test check that every accessor member
        /// resolves without running any of them. It is read only when a delegate is first built, never on a warm call.
        /// </summary>
        internal static bool ResolveOnly
        {
            get => resolveOnly;
            set => resolveOnly = value;
        }

        /// <summary>
        /// Gets the value at the given location or initializes it if null.
        /// </summary>
        /// <param name="location"></param>
        /// <param name="create"></param>
        /// <returns></returns>
        public static T LazyGet<T>(ref T location, Func<T> create)
            where T : class
        {
            if (create is null)
                throw new ArgumentNullException(nameof(create));

            if (location == null)
            {
                var value = create();
                if (resolveOnly && value is Delegate)
                    throw new AccessorResolvedException();

                Interlocked.CompareExchange(ref location, value, null);
            }

            return location;
        }

    }

    /// <summary>
    /// Thrown in place of returning an accessor's delegate while <see cref="AccessorUtil.ResolveOnly"/> is set.
    /// </summary>
    sealed class AccessorResolvedException : Exception
    {

    }

}
