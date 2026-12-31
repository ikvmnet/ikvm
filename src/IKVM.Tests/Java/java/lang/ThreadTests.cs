using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using CliWrap;
using CliWrap.Buffered;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using java.lang;
using java.security;
using java.util.concurrent;

using jdk.@internal.misc;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang
{

    [TestClass]
    public class ThreadTests
    {

        const string MainThreadSource = """
            package ikvm.tests.mainthread;

            public class Main {

                public static void main(String[] args) {
                    System.out.println(Thread.currentThread().getName());
                    System.out.println(new Thread().getName());
                }

            }
            """;

        class TestRunnable : Runnable
        {

            readonly Action action;

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            /// <param name="action"></param>
            /// <exception cref="System.ArgumentNullException"></exception>
            public TestRunnable(Action action)
            {
                this.action = action ?? throw new ArgumentNullException(nameof(action));
            }

            public void run()
            {
                action();
            }

        }

        /// <summary>
        /// Passes on the values that threads leave behind when they end.
        /// </summary>
        class TestThreadLocal : TerminatingThreadLocal
        {

            readonly Action<object> action;

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            /// <param name="action"></param>
            /// <exception cref="System.ArgumentNullException"></exception>
            public TestThreadLocal(Action<object> action)
            {
                this.action = action ?? throw new ArgumentNullException(nameof(action));
            }

            protected override void threadTerminated(object value)
            {
                action(value);
            }

        }

        /// <summary>
        /// Denies the thread that creates it access to any thread group.
        /// </summary>
        class ThreadGroupSecurityManager : SecurityManager
        {

            readonly Thread thread = Thread.currentThread();

            public override void checkAccess(ThreadGroup g)
            {
                if (Thread.currentThread() == thread)
                    throw new SecurityException(g.getName());
            }

            public override void checkPermission(Permission perm)
            {

            }

        }

        /// <summary>
        /// Runs the action on a .NET thread, waits until Java knows that the thread has ended, and returns the Java thread.
        /// </summary>
        /// <param name="action"></param>
        /// <returns></returns>
        static Thread RunDotNetThread(Action action)
        {
            var thread = (Thread)null;
            var dotNetThread = new global::System.Threading.Thread(() =>
            {
                thread = Thread.currentThread();
                action();
            });
            dotNetThread.Start();
            dotNetThread.Join();

            // Java learns it when the garbage collector finalizes an object the thread held
            for (var i = 0; i < 100 && thread.isAlive(); i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                Thread.sleep(10);
            }

            return thread;
        }

        /// <summary>
        /// Puts the current thread into a single-threaded COM apartment, as native code does.
        /// </summary>
        /// <param name="reserved"></param>
        /// <returns></returns>
        [DllImport("ole32.dll")]
        static extern int CoInitialize(IntPtr reserved);

        /// <summary>
        /// Takes the current thread out of its COM apartment.
        /// </summary>
        [DllImport("ole32.dll")]
        static extern void CoUninitialize();

        public TestContext TestContext { get; set; }

        [TestMethod]
        public void CanJoinThreads()
        {
            var t = new Thread[16];
            for (var i = 0; i < t.Length; i++)
                t[i] = new Thread(new TestRunnable(() => Thread.sleep(1000)));
            for (var i = 0; i < t.Length; i++)
                t[i].start();
            for (var i = 0; i < t.Length; i++)
                t[i].join();
        }

        [TestMethod]
        public void CanInterruptSleepingThread()
        {
            var e = (global::java.lang.Exception)null;
            var t = new Thread(new TestRunnable(() =>
            {
                try
                {
                    Thread.sleep(10000);
                }
                catch (InterruptedException _)
                {
                    e = _;
                }
            }));
            t.start();
            Thread.sleep(1000);
            t.interrupt();
            t.join();
            e.Should().BeOfType<InterruptedException>();
        }

        [TestMethod]
        public void CanInterruptWaitingThread()
        {
            var e = (global::java.lang.Exception)null;
            var t = new Thread(new TestRunnable(() =>
            {
                try
                {
                    var o = new global::java.lang.Object();
                    lock (o)
                        o.wait(100000);
                }
                catch (InterruptedException _)
                {
                    e = _;
                }
            }));
            t.start();
            Thread.sleep(1000);
            t.interrupt();
            t.join();
            e.Should().BeOfType<InterruptedException>();
        }

        [TestMethod]
        public void CanGetStackTrace()
        {
            foreach (var ste in Thread.currentThread().getStackTrace())
                TestContext.WriteLine(ste.ToString());
        }

        /// <summary>
        /// The java program is what names the main thread, so this has to start it.
        /// </summary>
        [TestMethod]
        public async Task CanGetNameOfMainThread()
        {
            var compiler = new InMemoryCompiler([new InMemoryCodeUnit("ikvm.tests.mainthread.Main", MainThreadSource)]);
            compiler.Compile();

            // the permission is lost if the tests were copied from another machine
            var java = Path.Combine(global::java.lang.System.getProperty("java.home"), "bin", "java");
            new global::java.io.File(java).setExecutable(true, false);

            var dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
            Directory.CreateDirectory(dir);

            try
            {
                var jar = Path.Combine(dir, "mainthread.jar");
                compiler.WriteJar(jar);

                var result = await Cli.Wrap(java)
                    .WithArguments(["-cp", jar, "ikvm.tests.mainthread.Main"])
                    .WithValidation(CommandResultValidation.None)
                    .ExecuteBufferedAsync();

                result.ExitCode.Should().Be(0, "the program reported: {0}", result.StandardError);
                result.StandardOutput.Split(['\r', '\n'], StringSplitOptions.RemoveEmptyEntries).Should().Equal("main", "Thread-0");
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        /// <summary>
        /// Java's own file chooser and drag and drop need this, and so do libraries that use COM.
        /// </summary>
        [TestMethod]
        public void CanInitializeComInNativeCode()
        {
            // only Windows has COM
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) == false)
                return;

            var result = -1;
            var thread = new Thread(new TestRunnable(() =>
            {
                result = CoInitialize(IntPtr.Zero);
                if (result >= 0)
                    CoUninitialize();
            }));
            thread.start();
            thread.join();

            result.Should().Be(0);
        }

        /// <summary>
        /// Code that shows windows of .NET on a Java thread needs this.
        /// </summary>
        [TestMethod]
        public void CanSetApartmentStateOfCurrentThread()
        {
            // only Windows has COM
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) == false)
                return;

            var state = global::System.Threading.ApartmentState.Unknown;
            var thread = new Thread(new TestRunnable(() =>
            {
                global::System.Threading.Thread.CurrentThread.TrySetApartmentState(global::System.Threading.ApartmentState.STA);
                state = global::System.Threading.Thread.CurrentThread.GetApartmentState();
            }));
            thread.start();
            thread.join();

            state.Should().Be(global::System.Threading.ApartmentState.STA);
        }

        [TestMethod]
        public void CanListThreadsOutsideOfMainGroup()
        {
            var group = Thread.currentThread().getThreadGroup();
            while (group.getParent() != null)
                group = group.getParent();

            var latch = new CountDownLatch(1);
            var thread = new Thread(group, new TestRunnable(() => latch.@await()));
            thread.start();

            try
            {
                Thread.getAllStackTraces().containsKey(thread).Should().BeTrue();
            }
            finally
            {
                latch.countDown();
                thread.join();
            }
        }

        /// <summary>
        /// Listing threads has permissions of its own, so it doesn't take access to the groups of the threads.
        /// </summary>
        [TestMethod]
        public void CanListThreadsWithoutAccessToThreadGroups()
        {
            var manager = global::java.lang.System.getSecurityManager();
            global::java.lang.System.setSecurityManager(new ThreadGroupSecurityManager());

            try
            {
                Thread.getAllStackTraces().containsKey(Thread.currentThread()).Should().BeTrue();
            }
            finally
            {
                global::java.lang.System.setSecurityManager(manager);
            }
        }

        /// <summary>
        /// The JDK frees the native buffers that it caches for a thread this way.
        /// </summary>
        [TestMethod]
        public void CanCleanUpThreadLocalOfDotNetThread()
        {
            var values = new List<(Thread, object)>();
            var local = new TestThreadLocal(value => values.Add((Thread.currentThread(), value)));
            var thread = RunDotNetThread(() => local.set("value"));

            thread.isAlive().Should().BeFalse();
            values.Should().Equal((thread, "value"));
        }

        [TestMethod]
        public void CanEndDotNetThreadWhenThreadLocalFailsToCleanUp()
        {
            var local = new TestThreadLocal(value => throw new IllegalStateException());
            var thread = RunDotNetThread(() => local.set("value"));

            thread.isAlive().Should().BeFalse();
        }

        /// <summary>
        /// Java starts once per process, on the first thread that uses it, so this needs a program of its own.
        /// </summary>
        [TestMethod]
        public async Task CanListThreadsAfterFirstThreadEnds()
        {
            // the program is published next to the tests, with its own copy of IKVM
            var path = Path.Combine(Path.GetDirectoryName(typeof(ThreadTests).Assembly.Location), "IKVM.Tests.FirstThread");
#if NETFRAMEWORK
            var command = Cli.Wrap(Path.Combine(path, "IKVM.Tests.FirstThread.exe"));
#else
            // its app host is built for the machine that built the tests, so start it with the dotnet that runs them
            var command = Cli.Wrap(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", "..", "dotnet")).WithArguments([
                "exec",
                Path.Combine(path, "IKVM.Tests.FirstThread.dll")]);
#endif

            var result = await command.WithValidation(CommandResultValidation.None).ExecuteBufferedAsync();
            result.ExitCode.Should().Be(0, "the program reported: {0}", result.StandardError);
        }

    }

}
