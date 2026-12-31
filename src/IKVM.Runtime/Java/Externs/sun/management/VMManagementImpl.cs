using System;
using System.Diagnostics;

using IKVM.Runtime;

namespace IKVM.Java.Externs.sun.management;

/// <summary>
/// Implements the native methods for 'sun.management.VMManagementImpl'.
/// </summary>
static class VMManagementImpl
{

    /// <summary>
    /// Runs since this class was first used. Unlike the system clock, nobody can set it.
    /// </summary>
    static readonly Stopwatch stopwatch = Stopwatch.StartNew();

    /// <summary>
    /// How long the process had been running by then.
    /// </summary>
    static readonly TimeSpan uptimeBefore = DateTime.UtcNow - Process.GetCurrentProcess().StartTime.ToUniversalTime();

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
    /// <returns>The number of threads that were ever started, including those of .NET that have run Java code.</returns>
    public static long getTotalThreadCount(object self)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        return global::java.lang.Thread.startedCount;
#endif
    }

    /// <summary>
    /// Implements the native method 'getLiveThreadCount'.
    /// </summary>
    /// <param name="self"></param>
    /// <returns>The number of threads that are running now.</returns>
    public static int getLiveThreadCount(object self)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        return global::java.lang.Thread.liveCount;
#endif
    }

    /// <summary>
    /// Implements the native method 'getPeakThreadCount'.
    /// </summary>
    /// <param name="self"></param>
    /// <returns>The highest number of threads that were running at the same time.</returns>
    public static int getPeakThreadCount(object self)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        return global::java.lang.Thread.peakCount;
#endif
    }

    /// <summary>
    /// Implements the native method 'getDaemonThreadCount'.
    /// </summary>
    /// <param name="self"></param>
    /// <returns>The number of daemon threads that are running now.</returns>
    public static int getDaemonThreadCount(object self)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        return global::java.lang.Thread.liveDaemonCount;
#endif
    }

}
