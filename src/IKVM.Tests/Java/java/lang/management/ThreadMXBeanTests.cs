using FluentAssertions;

using ikvm.runtime;

using java.lang;
using java.lang.management;
using java.util;
using java.util.concurrent;

using javax.management;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.java.lang.management
{

    [TestClass]
    public class ThreadMXBeanTests
    {

        /// <summary>
        /// Leaves its threads out of the count, as if they all started right after they were counted.
        /// </summary>
        class UncountedThreadGroup : ThreadGroup
        {

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            public UncountedThreadGroup() :
                base("uncounted")
            {

            }

            public override int activeCount()
            {
                return 0;
            }

        }

        /// <summary>
        /// Invokes a method of <see cref="ThreadGroup"/> that only the package can access.
        /// </summary>
        /// <param name="group"></param>
        /// <param name="name"></param>
        /// <param name="thread"></param>
        static void Invoke(ThreadGroup group, string name, Thread thread)
        {
            var method = ((Class)typeof(ThreadGroup)).getDeclaredMethod(name, typeof(Thread));
            method.setAccessible(true);
            method.invoke(group, thread);
        }

        /// <summary>
        /// Mirrored from jdk.javax/management/mxbean/ThreadMXBeanTest.
        /// Ensures that invalid thread ID values passed to ThreadMXBean result in null info results.
        /// </summary>
        [TestMethod]
        public void ShouldReturnNullForInvalidThreads()
        {
            var mbs = MBeanServerFactory.newMBeanServer();
            var tmb = ManagementFactory.getThreadMXBean();
            var smb = new StandardMBean(tmb, typeof(ThreadMXBean), true);
            var on = new ObjectName("a:type=ThreadMXBean");
            mbs.registerMBean(smb, on);

            var proxy = (ThreadMXBean)JMX.newMXBeanProxy(mbs, on, typeof(ThreadMXBean));
            var ids1 = proxy.getAllThreadIds();

            // add some random ids to the list so we'll get back null ThreadInfo
            var ids2 = new long[ids1.Length + 10];
            global::java.lang.System.arraycopy(ids1, 0, ids2, 0, ids1.Length);
            var r = new Random();
            for (var i = ids1.Length; i < ids2.Length; i++)
                ids2[i] = Math.abs(r.nextLong());

            // produces an exception if null values not handled
            var info = proxy.getThreadInfo(ids2);
            var sawNull = false;
            foreach (var ti in info)
                if (ti == null)
                    sawNull = true;

            sawNull.Should().BeTrue();
        }

        /// <summary>
        /// A thread that is being started, for example, is in its group before it is alive.
        /// </summary>
        [TestMethod]
        [Timeout(60000)]
        public void ShouldIgnoreThreadsThatAreNotAlive()
        {
            var group = new ThreadGroup("group");
            var thread = new Thread(group, "not alive");
            Invoke(group, "add", thread);

            try
            {
                var ids = ManagementFactory.getThreadMXBean().getAllThreadIds();
                ids.Should().Contain(Thread.currentThread().getId());
                ids.Should().NotContain(thread.getId());
            }
            finally
            {
                Invoke(group, "threadTerminated", thread);
                group.destroy();
            }
        }

        [TestMethod]
        public void ShouldReturnThreadsThatStartAfterTheyWereCounted()
        {
            var group = new UncountedThreadGroup();
            var latch = new CountDownLatch(1);
            var threads = new Thread[64];
            for (var i = 0; i < threads.Length; i++)
                threads[i] = new Thread(group, Delegates.toRunnable(() => latch.@await()));
            for (var i = 0; i < threads.Length; i++)
                threads[i].start();

            try
            {
                var ids = ManagementFactory.getThreadMXBean().getAllThreadIds();
                for (var i = 0; i < threads.Length; i++)
                    ids.Should().Contain(threads[i].getId());
            }
            finally
            {
                latch.countDown();
                for (var i = 0; i < threads.Length; i++)
                    threads[i].join();
                group.destroy();
            }
        }

        [TestMethod]
        public void ShouldReturnThreadOnceWhenTwoGroupsHoldIt()
        {
            var group = new ThreadGroup("group");
            var thread = Thread.currentThread();
            Invoke(group, "add", thread);

            try
            {
                var ids = ManagementFactory.getThreadMXBean().getAllThreadIds();
                ids.Should().ContainSingle(i => i == thread.getId());
            }
            finally
            {
                Invoke(group, "threadTerminated", thread);
                group.destroy();
            }
        }

        [TestMethod]
        public void ShouldReturnThreadsOutsideOfMainGroup()
        {
            var group = Thread.currentThread().getThreadGroup();
            while (group.getParent() != null)
                group = group.getParent();

            var latch = new CountDownLatch(1);
            var thread = new Thread(group, Delegates.toRunnable(() => latch.@await()));
            thread.start();

            try
            {
                var bean = ManagementFactory.getThreadMXBean();
                bean.getAllThreadIds().Should().Contain(thread.getId());
                bean.getThreadInfo(thread.getId()).Should().NotBeNull();
            }
            finally
            {
                latch.countDown();
                thread.join();
            }
        }

    }

}
