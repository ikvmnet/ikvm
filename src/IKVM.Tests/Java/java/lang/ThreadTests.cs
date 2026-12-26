using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

using CliWrap;
using CliWrap.Buffered;

using FluentAssertions;

using java.lang;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang
{

    [TestClass]
    public class ThreadTests
    {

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
