using System;
using System.Runtime.CompilerServices;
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
        /// Gets the value at the given location, or creates it if the location is null.
        /// </summary>
        /// <remarks>
        /// Accessors call this on every access, so the path that finds the value must not allocate. Pass what
        /// <paramref name="create"/> needs as <paramref name="state"/> and make <paramref name="create"/> a static lambda:
        /// C# caches a lambda that captures nothing, while a lambda that captures a local, a parameter or <c>this</c>, or
        /// a method group, is a new delegate every time the expression is evaluated, whether or not the value exists.
        /// Several threads may each create a value, but all of them get the one that was stored first.
        /// </remarks>
        /// <typeparam name="T"></typeparam>
        /// <typeparam name="TState"></typeparam>
        /// <param name="location"></param>
        /// <param name="state"></param>
        /// <param name="create"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static T LazyGet<T, TState>(ref T location, TState state, Func<TState, T> create)
            where T : class
        {
            return location ?? Create(ref location, state, create);
        }

        /// <summary>
        /// Creates the value for <see cref="LazyGet{T, TState}(ref T, TState, Func{TState, T})"/>, kept apart so the
        /// path that finds the value stays small enough to inline.
        /// </summary>
        /// <typeparam name="T"></typeparam>
        /// <typeparam name="TState"></typeparam>
        /// <param name="location"></param>
        /// <param name="state"></param>
        /// <param name="create"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static T Create<T, TState>(ref T location, TState state, Func<TState, T> create)
            where T : class
        {
            if (create is null)
                throw new ArgumentNullException(nameof(create));

            var value = create(state);
            if (resolveOnly && value is Delegate)
                throw new AccessorResolvedException();

            return Interlocked.CompareExchange(ref location, value, null) ?? value;
        }

    }

    /// <summary>
    /// Thrown in place of returning an accessor's delegate while <see cref="AccessorUtil.ResolveOnly"/> is set.
    /// </summary>
    sealed class AccessorResolvedException : Exception
    {

    }

}
