using System;
using System.Diagnostics;
using System.Threading;

using IKVM.Runtime;
using IKVM.Runtime.Accessors.Java.Lang;

namespace IKVM.Java.Externs.sun.management;

/// <summary>
/// Implements the native methods for 'sun.management.VMManagementImpl'.
/// </summary>
static class VMManagementImpl
{

#if FIRST_PASS == false

    static ThreadAccessor threadAccessor;

    /// <summary>
    /// Gets the access to the private members of 'java.lang.Thread'.
    /// </summary>
    static ThreadAccessor ThreadAccessor => JVM.Internal.BaseAccessors.Get(ref threadAccessor);

#endif

    /// <summary>
    /// Runs since this class was first used. Unlike the system clock, nobody can set it.
    /// </summary>
    static readonly Stopwatch stopwatch = Stopwatch.StartNew();

    /// <summary>
    /// How long the process had been running by then.
    /// </summary>
    static readonly TimeSpan uptimeBefore = DateTime.UtcNow - Process.GetCurrentProcess().StartTime.ToUniversalTime();

    /// <summary>
    /// Guards the highest numbers of threads.
    /// </summary>
    static readonly object threadLock = new object();

    /// <summary>
    /// The highest number of threads that was counted since the last reset.
    /// </summary>
    static int peakThreadCount;

    /// <summary>
    /// The highest number of threads without a 'java.lang.Thread' that was counted.
    /// </summary>
    static int otherThreadCount;

    /// <summary>
    /// Implements the native method 'getUptime0'.
    /// </summary>
    /// <param name="self"></param>
    /// <returns>The time in milliseconds since the process was started.</returns>
    public static long getUptime0(object self)
    {
        return (long)(uptimeBefore + stopwatch.Elapsed).TotalMilliseconds;
    }

    /// <summary>
    /// Implements the native method 'getTotalClassCount'.
    /// </summary>
    /// <param name="self"></param>
    /// <returns>The number of classes that were ever loaded. A class of an assembly only counts once Java asks for it.</returns>
    public static long getTotalClassCount(object self)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        return JVM.Context.ClassLoaderFactory.LoadedClassCount;
#endif
    }

    /// <summary>
    /// Implements the native method 'getUnloadedClassCount'.
    /// </summary>
    /// <param name="self"></param>
    /// <returns>Always 0, because no class is unloaded.</returns>
    public static long getUnloadedClassCount(object self)
    {
        return 0;
    }

    /// <summary>
    /// Implements the native method 'getTotalThreadCount'.
    /// </summary>
    /// <param name="self"></param>
    /// <returns>The number of 'java.lang.Thread' objects that were created so far, plus the highest number of other threads that was counted.</returns>
    /// <remarks>
    /// Nobody knows how many other threads were started, so this isn't exact. It never goes down and is never lower than
    /// the peak.
    /// </remarks>
    public static long getTotalThreadCount(object self)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        CountThreads();
        return ThreadAccessor.GetThreadSeqNumber() + otherThreadCount;
#endif
    }

    /// <summary>
    /// Implements the native method 'getLiveThreadCount'.
    /// </summary>
    /// <param name="self"></param>
    /// <returns>The number of threads that the process has now, with those of .NET and native ones.</returns>
    public static int getLiveThreadCount(object self)
    {
        return CountThreads();
    }

    /// <summary>
    /// Implements the native method 'getPeakThreadCount'.
    /// </summary>
    /// <param name="self"></param>
    /// <returns>The highest number of threads that was counted since the last reset.</returns>
    /// <remarks>
    /// The threads are only counted when somebody asks for one of these numbers, so threads that start and end in between
    /// are missing.
    /// </remarks>
    public static int getPeakThreadCount(object self)
    {
        CountThreads();
        return peakThreadCount;
    }

    /// <summary>
    /// Implements the native method 'getDaemonThreadCount'.
    /// </summary>
    /// <param name="self"></param>
    /// <returns>The number of threads that the process has now, without those that Java knows as non-daemon threads.</returns>
    /// <remarks>
    /// Threads that Java doesn't know count as daemon threads.
    /// </remarks>
    public static int getDaemonThreadCount(object self)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        var count = CountThreads();

        // nonDaemonCount is negative for a moment if a thread ends right after its start, and too high until .NET threads
        // that have ended are collected
        return Math.Min(Math.Max(count - Volatile.Read(ref global::java.lang.Thread.nonDaemonCount[0]), 0), count);
#endif
    }

    /// <summary>
    /// Sets the peak to the number of threads that the process has now.
    /// </summary>
    public static void ResetPeakThreadCount()
    {
        var count = CountThreads();
        lock (threadLock)
            peakThreadCount = count;
    }

    /// <summary>
    /// Counts the threads of the process and remembers the highest numbers.
    /// </summary>
    /// <returns>The number of threads that the process has now.</returns>
    /// <remarks>
    /// Takes some milliseconds on Windows, which lists the threads of all processes for it.
    /// </remarks>
    static int CountThreads()
    {
        // comes first, so that threads that end in the meantime aren't taken for others
        var known = ((object[])IKVM.Java.Externs.java.lang.Thread.getThreads()).Length;
        using var process = Process.GetCurrentProcess();
        var count = process.Threads.Count;

        lock (threadLock)
        {
            peakThreadCount = Math.Max(peakThreadCount, count);
            otherThreadCount = Math.Max(otherThreadCount, count - known);
        }

        return count;
    }

}
