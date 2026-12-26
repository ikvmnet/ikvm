using System;

using FluentAssertions;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Waits for objects that have to go away.
    /// </summary>
    static class Unloading
    {

        /// <summary>
        /// Makes a reference that lasts until nothing is left of the object, even if a finalizer brings it back.
        /// </summary>
        /// <param name="o"></param>
        /// <returns></returns>
        public static WeakReference Track(object o) => new WeakReference(o, trackResurrection: true);

        /// <summary>
        /// Collects garbage until nothing is left of the objects, and fails if they stay.
        /// </summary>
        /// <param name="references"></param>
        public static void ShouldGoAway(params WeakReference[] references)
        {
            // some objects take a few collections, because they are held until a finalizer has run
            for (int n = 0; n < 20 && Array.Exists(references, r => r.IsAlive); n++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            references.Should().AllSatisfy(r => r.IsAlive.Should().BeFalse());
        }

    }

}
