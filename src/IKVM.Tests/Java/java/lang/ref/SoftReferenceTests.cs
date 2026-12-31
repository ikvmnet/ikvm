using System;
using System.Collections.Concurrent;
using System.Reflection;
using System.Runtime.CompilerServices;

using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Runtime;
using IKVM.Tests.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang.@ref;

/// <summary>
/// Tests how long soft references keep classes that can be unloaded, and their class loaders.
/// </summary>
[TestClass]
public class SoftReferenceTests
{

    /// <summary>
    /// Has the class that the tests load.
    /// </summary>
    static InMemoryCompiler compiler;

    /// <summary>
    /// Compiles the class that the tests load.
    /// </summary>
    /// <param name="context">Not used.</param>
    [ClassInitialize]
    public static void Initialize(TestContext context)
    {
        compiler = new InMemoryCompiler([new InMemoryCodeUnit("Cached", "public class Cached { public static Object reference; }")]);
        compiler.Compile();
    }

    /// <summary>
    /// Loads a class in a class loader of its own, and makes a soft reference to one of them. Nothing else holds them.
    /// </summary>
    /// <param name="toClassLoader">Whether the reference is to the class loader instead of the class.</param>
    /// <param name="tracks">Tell when the class loader and the class are gone.</param>
    /// <param name="queue">The queue of the reference, or <c>null</c>.</param>
    /// <returns>The reference.</returns>
    [MethodImpl(MethodImplOptions.NoInlining)]
    static global::java.lang.@ref.SoftReference Create(bool toClassLoader, out WeakReference[] tracks, global::java.lang.@ref.ReferenceQueue queue = null)
    {
        var loader = new CompiledClassLoader(global::java.lang.ClassLoader.getSystemClassLoader(), compiler);
        var type = loader.loadClass("Cached");
        type.newInstance();
        tracks = [Unloading.Track(loader), Unloading.Track(type)];
        return new global::java.lang.@ref.SoftReference(toClassLoader ? loader : type, queue);
    }

    /// <summary>
    /// Has a soft reference looked after as if memory were short.
    /// </summary>
    /// <param name="reference">The soft reference.</param>
    static void LetGo(global::java.lang.@ref.SoftReference reference)
    {
        var field = typeof(global::java.lang.@ref.Reference).GetField("weakRef", BindingFlags.NonPublic | BindingFlags.Instance);
        var inner = (SoftClassReference)field.GetValue(reference);

        lock (SoftClassReference.Keepers)
            inner.Keep(Environment.TickCount, 0).Should().BeFalse();
    }

    /// <summary>
    /// A few garbage collections don't empty a soft reference as long as there is memory.
    /// </summary>
    /// <param name="toClassLoader">Whether the reference is to the class loader instead of the class.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void KeepsWhatCanBeUnloadedWhileThereIsMemory(bool toClassLoader)
    {
        SkipIfMemoryIsShort();

        var reference = Create(toClassLoader, out var tracks);
        for (int n = 0; n < 5; n++)
            Unloading.Collect();

        tracks.Should().AllSatisfy(t => t.IsAlive.Should().BeTrue());
        reference.get().Should().NotBeNull();
        reference.isEnqueued().Should().BeFalse();
    }

    /// <summary>
    /// If memory is short, the class loader goes away with its class, and the soft reference gets into its queue.
    /// </summary>
    /// <param name="toClassLoader">Whether the reference is to the class loader instead of the class.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LetsGoWhenMemoryIsShort(bool toClassLoader)
    {
        Unloading.SkipIfNotSupported();

        var queue = new global::java.lang.@ref.ReferenceQueue();
        var reference = Create(toClassLoader, out var tracks, queue);
        LetGo(reference);
        Unloading.ShouldGoAway(tracks);
        reference.get().Should().BeNull();
        queue.poll().Should().BeSameAs(reference);
    }

    /// <summary>
    /// The time counts from the first garbage collection after the last use, also when the clock starts over.
    /// </summary>
    [TestMethod]
    public void KeepsForSomeTimeAfterLastUse()
    {
        SkipIfMemoryIsShort();

        var target = new object();
        var reference = new SoftClassReference(target);
        var time = int.MaxValue - 1000;

        // no garbage collection can come in between
        lock (SoftClassReference.Keepers)
        {
            // the clock starts over a second after the first collection
            reference.Keep(time, 3000).Should().BeTrue();
            reference.Keep(unchecked(time + 2999), 3000).Should().BeTrue();
            reference.Keep(unchecked(time + 3000), 3000).Should().BeFalse();

            // what is still there after its time can be used again
            reference.Target.Should().BeSameAs(target);
            time = unchecked(time + 10000);
            reference.Keep(time, 3000).Should().BeTrue();
            reference.Keep(time + 2999, 3000).Should().BeTrue();

            // each use counts
            reference.Target.Should().BeSameAs(target);
            time += 10000;
            reference.Keep(time, 3000).Should().BeTrue();
            reference.Keep(time + 2999, 3000).Should().BeTrue();
            reference.Keep(time + 3000, 3000).Should().BeFalse();
        }

        GC.KeepAlive(target);
    }

    /// <summary>
    /// A program that clears a soft reference doesn't have to wait.
    /// </summary>
    /// <param name="toClassLoader">Whether the reference is to the class loader instead of the class.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LetsGoWhenCleared(bool toClassLoader)
    {
        var reference = Create(toClassLoader, out var tracks);
        reference.clear();
        reference.get().Should().BeNull();
        Unloading.ShouldGoAway(tracks);
    }

    /// <summary>
    /// The same is true for one that the program puts into its queue.
    /// </summary>
    /// <param name="toClassLoader">Whether the reference is to the class loader instead of the class.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void LetsGoWhenEnqueued(bool toClassLoader)
    {
        var queue = new global::java.lang.@ref.ReferenceQueue();
        var reference = Create(toClassLoader, out var tracks, queue);
        reference.enqueue().Should().BeTrue();
        reference.get().Should().BeNull();
        queue.poll().Should().BeSameAs(reference);
        Unloading.ShouldGoAway(tracks);
    }

    /// <summary>
    /// A soft reference that nothing holds keeps nothing.
    /// </summary>
    /// <param name="toClassLoader">Whether the reference is to the class loader instead of the class.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DoesNotKeepAnythingWhenUnreachable(bool toClassLoader)
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference[] Drop()
        {
            Create(toClassLoader, out var tracks);
            return tracks;
        }

        Unloading.ShouldGoAway(Drop());
    }

    /// <summary>
    /// A cache in the classes of a class loader goes away together with them.
    /// </summary>
    /// <param name="toClassLoader">Whether the reference is to the class loader instead of the class.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void DoesNotKeepAnythingWhenOnlyItsReferentHoldsIt(bool toClassLoader)
    {
        [MethodImpl(MethodImplOptions.NoInlining)]
        WeakReference[] Drop()
        {
            var reference = Create(toClassLoader, out var tracks);
            var type = (global::java.lang.Class)tracks[1].Target;
            type.getField("reference").set(null, reference);
            return tracks;
        }

        Unloading.ShouldGoAway(Drop());
    }

    /// <summary>
    /// An object with a soft reference that its finalizer gives to somebody else.
    /// </summary>
    /// <param name="reference">The soft reference.</param>
    /// <param name="saved">Gets the soft reference.</param>
    sealed class Holder(global::java.lang.@ref.SoftReference reference, ConcurrentQueue<global::java.lang.@ref.SoftReference> saved)
    {

        /// <summary>
        /// Gives the soft reference away.
        /// </summary>
        ~Holder() => saved.Enqueue(reference);

    }

    /// <summary>
    /// A soft reference that a finalizer brings back still has its class, so it can't be in its queue.
    /// </summary>
    /// <param name="toClassLoader">Whether the reference is to the class loader instead of the class.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void IsNotEnqueuedWhenFinalizerBringsItBack(bool toClassLoader)
    {
        SkipIfMemoryIsShort();

        var saved = new ConcurrentQueue<global::java.lang.@ref.SoftReference>();

        [MethodImpl(MethodImplOptions.NoInlining)]
        void Drop() => new Holder(Create(toClassLoader, out _, new global::java.lang.@ref.ReferenceQueue()), saved);

        Drop();
        for (int n = 0; n < 5; n++)
            Unloading.Collect();

        var reference = saved.Should().ContainSingle().Which;
        reference.isEnqueued().Should().BeFalse();
        reference.get().Should().NotBeNull();
    }

    /// <summary>
    /// Skips a test that needs memory, if this process has already used its share.
    /// </summary>
    static void SkipIfMemoryIsShort()
    {
        if (SoftClassReference.GetTimeToKeep() == 0)
            Assert.Inconclusive("Memory is short.");
    }

}
