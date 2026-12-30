using System;
using System.Diagnostics;
using System.Threading;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Waits for objects that have to go away.
    /// </summary>
    static class Unloading
    {

        /// <summary>
        /// Gets whether the classes of a class loader go away on this version of .NET.
        /// </summary>
        /// <remarks>
        /// .NET Framework has the version 4. Up to .NET 9 the classes stay, because .NET itself can crash when several
        /// assemblies that refer to each other are unloaded.
        /// </remarks>
        public static bool IsSupported => Environment.Version.Major is 4 or >= 10;

        /// <summary>
        /// Skips the test on a version of .NET where classes stay.
        /// </summary>
        public static void SkipIfNotSupported()
        {
            if (IsSupported == false)
                Assert.Inconclusive($"Classes are not unloaded on .NET {Environment.Version}.");
        }

        /// <summary>
        /// Makes a reference that lasts until nothing is left of the object, even if a finalizer brings it back.
        /// </summary>
        /// <param name="o">The object.</param>
        /// <returns>The reference.</returns>
        public static WeakReference Track(object o) => new WeakReference(o, trackResurrection: true);

        /// <summary>
        /// Collects garbage and waits until its finalizers have run.
        /// </summary>
        public static void Collect()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        /// <summary>
        /// Collects garbage until nothing is left of the objects, and fails if they stay. Skips the rest of the test on a
        /// version of .NET where classes stay.
        /// </summary>
        /// <param name="references">References to the objects.</param>
        public static void ShouldGoAway(params WeakReference[] references)
        {
            SkipIfNotSupported();

            // some objects take a few collections, because they are held until a finalizer has run, or until a thread that has
            // done its work is gone; on a busy computer that can take a while
            var time = Stopwatch.StartNew();
            for (int n = 0; Array.Exists(references, r => r.IsAlive) && time.Elapsed < TimeSpan.FromSeconds(30); n++)
            {
                if (n >= 5)
                    Thread.Sleep(20);

                Collect();
            }

            references.Should().AllSatisfy(r => r.IsAlive.Should().BeFalse());
        }

    }

}
