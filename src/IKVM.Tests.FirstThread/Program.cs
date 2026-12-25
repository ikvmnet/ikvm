using System;
using System.Runtime.CompilerServices;
using System.Threading;

namespace IKVM.Tests.FirstThread
{

    /// <summary>
    /// Checks how Java keeps track of the first thread that uses it, and of the finalizer thread, which cleans up after
    /// that one. Java starts once per process, so the tests can't check this in their own process. They run this program
    /// instead, which finds IKVM in their output directory.
    /// </summary>
    static class Program
    {

        static object firstThread;
        static int firstActiveCount;
        static int laterActiveCount;

        /// <summary>
        /// Java starts on the thread that first runs or compiles code that uses it, so no Java type may appear here.
        /// </summary>
        /// <returns></returns>
        static int Main()
        {
            Run(UseJava, Timeout.InfiniteTimeSpan);
            if (firstActiveCount != 1)
                Console.Error.WriteLine($"Thread.activeCount() returned {firstActiveCount} on the only thread that uses Java.");

            if (WaitForFirstThread() == false)
                Console.Error.WriteLine("Java still considers the first thread alive after it ended.");
            else if (Run(ListThreads, TimeSpan.FromSeconds(30)) == false)
                Console.Error.WriteLine("Thread.getAllStackTraces() did not return after the first thread ended.");
            else if (laterActiveCount != 1)
                Console.Error.WriteLine($"Thread.activeCount() returned {laterActiveCount} on the only thread that uses Java after the first one ended.");

            return firstActiveCount == 1 && laterActiveCount == 1 ? 0 : 1;
        }

        /// <summary>
        /// Runs the method on a new thread, and returns whether it ended in time.
        /// </summary>
        /// <param name="method"></param>
        /// <param name="timeout"></param>
        /// <returns></returns>
        static bool Run(ThreadStart method, TimeSpan timeout)
        {
            var thread = new Thread(method) { IsBackground = true };
            thread.Start();
            return thread.Join(timeout);
        }

        /// <summary>
        /// Runs on the first thread that uses Java.
        /// </summary>
        static void UseJava()
        {
            firstThread = java.lang.Thread.currentThread();
            firstActiveCount = java.lang.Thread.activeCount();

            // leaves something to clean up when the thread has ended
            new java.lang.ThreadLocal().set("value");
        }

        /// <summary>
        /// Java learns that a .NET thread has ended when the garbage collector finalizes an object the thread held.
        /// </summary>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static bool WaitForFirstThread()
        {
            for (var i = 0; i < 100 && ((java.lang.Thread)firstThread).isAlive(); i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Thread.Sleep(10);
            }

            return ((java.lang.Thread)firstThread).isAlive() == false;
        }

        /// <summary>
        /// Runs on another thread after the first one ended.
        /// </summary>
        static void ListThreads()
        {
            java.lang.Thread.getAllStackTraces();
            laterActiveCount = java.lang.Thread.activeCount();
        }

    }

}
