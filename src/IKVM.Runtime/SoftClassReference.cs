using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace IKVM.Runtime;

/// <summary>
/// Refers to a class or a class loader for a <c>java.lang.ref.SoftReference</c>, and keeps it for some time after its
/// last use.
/// </summary>
/// <remarks>
/// A program can cache the classes that it compiles in soft references, as Nashorn does for its scripts. If they went
/// after a few garbage collections, it would have to compile them again and again. HotSpot keeps what a soft reference
/// refers to for a second per free megabyte after its last use. This class does the same, but not for less than
/// <see cref="MinimumTime"/> or more than <see cref="MaximumTime"/>.
/// </remarks>
sealed class SoftClassReference : WeakReference
{

    /// <summary>
    /// Milliseconds that a target is kept even if other processes fill the memory of the computer.
    /// </summary>
    const long MinimumTime = 60 * 1000;

    /// <summary>
    /// Milliseconds after which a target goes, however much memory there is. A class that is used less often can be
    /// compiled again, and a class loader that nobody needs any more shouldn't stay for hours.
    /// </summary>
    const long MaximumTime = 10 * 60 * 1000;

    /// <summary>
    /// The references that keep their targets. Whoever uses the list or a field of a reference has to lock the list.
    /// </summary>
    internal static readonly List<WeakReference<SoftClassReference>> Keepers = new();

    /// <summary>
    /// Whether a <see cref="Watcher"/> waits for the next garbage collection.
    /// </summary>
    static bool watched;

    /// <summary>
    /// The target while it is kept. After that, only the base class knows it.
    /// </summary>
    object kept;

    /// <summary>
    /// Whether the target was used since the last garbage collection.
    /// </summary>
    bool used;

    /// <summary>
    /// Time of the first garbage collection after the last use, see <see cref="Environment.TickCount"/>.
    /// </summary>
    int lastUse;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    /// <param name="target">The class or class loader.</param>
    public SoftClassReference(object target) :
        base(target)
    {
        lock (Keepers)
            Use(target);
    }

    /// <inheritdoc />
    public override object Target
    {
        get
        {
            lock (Keepers)
            {
                var target = kept ?? base.Target;
                if (target != null)
                    Use(target);

                return target;
            }
        }
        set
        {
            lock (Keepers)
            {
                kept = null;
                base.Target = value;
            }
        }
    }

    /// <inheritdoc />
    public override bool IsAlive
    {
        get
        {
            // the base class doesn't know the target any more if a finalizer has brought this reference back
            lock (Keepers)
                return kept != null || base.IsAlive;
        }
    }

    /// <summary>
    /// Remembers that the target is in use, and keeps it from now on.
    /// </summary>
    /// <param name="target">The target.</param>
    void Use(object target)
    {
        used = true;
        if (kept != null)
            return;

        if (watched == false)
        {
            new Watcher();
            watched = true;
        }

        // a finalizer can bring a soft reference back, which has to be looked after as before
        Keepers.Add(new WeakReference<SoftClassReference>(this, trackResurrection: true));
        kept = target;

        // many new classes can fill the memory before the next garbage collection
        if (GetTimeToKeep() == 0)
            LetGo(0);
    }

    /// <summary>
    /// Lets go of all targets that weren't used for too long.
    /// </summary>
    /// <param name="timeToKeep">Milliseconds to keep a target after its last use.</param>
    static void LetGo(long timeToKeep)
    {
        var now = Environment.TickCount;
        Keepers.RemoveAll(r => r.TryGetTarget(out var reference) == false || reference.Keep(now, timeToKeep) == false);
    }

    /// <summary>
    /// Keeps the target, or lets go of it if it wasn't used for too long.
    /// </summary>
    /// <param name="now">The time, see <see cref="Environment.TickCount"/>.</param>
    /// <param name="timeToKeep">Milliseconds to keep a target after its last use.</param>
    /// <returns>Whether the target is still kept.</returns>
    internal bool Keep(int now, long timeToKeep)
    {
        if (used)
        {
            used = false;
            lastUse = now;
        }

        if (unchecked((uint)(now - lastUse)) >= timeToKeep)
            kept = null;

        return kept != null;
    }

    /// <summary>
    /// Gets how many milliseconds a target is kept after its last use. Once this process has used up its share of the
    /// memory, that is none at all, and the target goes as quickly as what any other soft reference refers to.
    /// </summary>
    /// <remarks>
    /// The garbage collector doesn't ask us before it runs out of memory, and it takes two collections to unload a class.
    /// So memory counts as short long before a fixed limit is reached. If only other processes fill the memory of the
    /// computer, what is in constant use still stays, because compiling it again and again would help nobody.
    /// </remarks>
    /// <returns>The time in milliseconds.</returns>
    internal static long GetTimeToKeep()
    {
#if NETFRAMEWORK
        var status = new MemoryStatus() { Length = Marshal.SizeOf<MemoryStatus>() };
        if (RuntimeUtil.IsWindows == false || GlobalMemoryStatusEx(ref status) == false)
            return 0;

        var own = Math.Min(status.AvailableVirtual - status.TotalVirtual / 2, status.TotalPhysical / 2 - GC.GetTotalMemory(false));
        var computer = status.AvailablePhysical - status.TotalPhysical / 10;
#else
        var info = GC.GetGCMemoryInfo();
        var own = info.TotalAvailableMemoryBytes / 2 - GC.GetTotalMemory(false);
        var computer = info.HighMemoryLoadThresholdBytes - info.MemoryLoadBytes;
#endif

        if (own <= 0)
            return 0;

        var megabytes = Math.Min(own, computer) / (1024 * 1024);
        return Math.Min(Math.Max(megabytes * 1000, MinimumTime), MaximumTime);
    }

#if NETFRAMEWORK

    /// <summary>
    /// Describes the memory of the computer and the address space of the process.
    /// </summary>
    [StructLayout(LayoutKind.Sequential)]
    struct MemoryStatus
    {

        /// <summary>Size of this structure in bytes.</summary>
        public int Length;

        /// <summary>Percentage of the physical memory that is in use.</summary>
        public int MemoryLoad;

        /// <summary>Bytes of physical memory.</summary>
        public long TotalPhysical;

        /// <summary>Bytes of physical memory that are free.</summary>
        public long AvailablePhysical;

        /// <summary>Bytes that all processes together can have in memory and in the paging file.</summary>
        public long TotalPageFile;

        /// <summary>Bytes of it that are free.</summary>
        public long AvailablePageFile;

        /// <summary>Bytes of address space that the process has.</summary>
        public long TotalVirtual;

        /// <summary>Bytes of address space that are free.</summary>
        public long AvailableVirtual;

        /// <summary>Always zero.</summary>
        public long AvailableExtendedVirtual;

    }

    /// <summary>
    /// Invokes the native 'GlobalMemoryStatusEx' function.
    /// </summary>
    /// <param name="status">Gets the result. Its length has to be set.</param>
    /// <returns>Whether the function succeeded.</returns>
    [DllImport("kernel32", SetLastError = false)]
    static extern bool GlobalMemoryStatusEx(ref MemoryStatus status);

#endif

    /// <summary>
    /// Looks after the references following each garbage collection. Nothing refers to it, so its finalizer runs then.
    /// </summary>
    sealed class Watcher
    {

        /// <summary>
        /// Lets go of what wasn't used for too long. Another instance waits for the next garbage collection.
        /// </summary>
        ~Watcher()
        {
            if (Environment.HasShutdownStarted)
                return;

            try
            {
                lock (Keepers)
                {
                    LetGo(GetTimeToKeep());

                    if (Keepers.Count > 0)
                        new Watcher();
                    else
                        watched = false;
                }
            }
            catch (OutOfMemoryException)
            {
                // it would end the process here
                GC.ReRegisterForFinalize(this);
            }
        }

    }

}
