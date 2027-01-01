package ikvm.tests.java.java.lang.management;

import java.lang.management.ClassLoadingMXBean;
import java.lang.management.ManagementFactory;
import java.lang.management.ThreadMXBean;
import java.lang.reflect.Proxy;
import java.net.URL;
import java.net.URLClassLoader;
import java.util.concurrent.CountDownLatch;
import java.util.function.BooleanSupplier;

/**
 * The numbers of threads and classes that monitoring tools ask for. All threads of the process count, so others can start
 * and end at any time. The tests start so many threads of their own that a few others make no difference.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class PlatformBeanCountTests {

    static final int DAEMONS = 30;
    static final int OTHERS = 20;
    static final int ALL = DAEMONS + OTHERS;

    static final ThreadMXBean threads = ManagementFactory.getThreadMXBean();

    static void check(boolean condition, String message) {
        if (!condition)
            throw new AssertionError(message + ": " + threads.getThreadCount() + " threads, " + threads.getDaemonThreadCount() + " daemons, peak "
                + threads.getPeakThreadCount() + ", started " + threads.getTotalStartedThreadCount());
    }

    /**
     * Waits until the condition holds. The operating system still counts a thread for a moment after Java has seen its end.
     */
    static void await(BooleanSupplier condition, String message) throws InterruptedException {
        long end = System.nanoTime() + 30_000_000_000L;
        while (!condition.getAsBoolean()) {
            check(System.nanoTime() < end, message);
            Thread.sleep(10);
        }
    }

    /**
     * Starts threads that wait for the latch.
     */
    static Thread[] start(CountDownLatch latch) {
        Thread[] started = new Thread[ALL];
        for (int i = 0; i < started.length; i++) {
            started[i] = new Thread(() -> {
                try {
                    latch.await();
                } catch (InterruptedException e) {
                    throw new AssertionError(e);
                }
            });
            started[i].setDaemon(i < DAEMONS);
            started[i].start();
        }
        return started;
    }

    static void join(Thread[] started) throws InterruptedException {
        for (Thread thread : started)
            thread.join();
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void threadCountsShouldFollowTheThreads() throws Throwable {
        long startedBefore = threads.getTotalStartedThreadCount();
        CountDownLatch latch = new CountDownLatch(1);
        Thread[] started = start(latch);
        int count;
        int daemons;
        try {
            count = threads.getThreadCount();
            daemons = threads.getDaemonThreadCount();
            check(count >= ALL, "should count threads that wait");
            check(daemons >= DAEMONS, "should count daemon threads");
            check(threads.getPeakThreadCount() >= count, "the peak should be at least " + count);
            check(threads.getPeakThreadCount() >= daemons + OTHERS, "should not count other threads as daemon threads");
        } finally {
            latch.countDown();
        }
        join(started);
        await(() -> threads.getThreadCount() <= count - ALL / 2, "should not count threads that have ended");
        await(() -> threads.getDaemonThreadCount() <= daemons - DAEMONS / 2, "should not count daemon threads that have ended");
        check(threads.getPeakThreadCount() >= count, "the peak should stay at " + count);
        long startedAfter = threads.getTotalStartedThreadCount();
        check(startedAfter >= startedBefore + ALL, "should count threads that were started");
        check(startedAfter >= threads.getPeakThreadCount(), "at least as many threads should have started as there were");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canResetPeakThreadCount() throws Throwable {
        CountDownLatch latch = new CountDownLatch(1);
        Thread[] started = start(latch);
        int count;
        try {
            count = threads.getThreadCount();
        } finally {
            latch.countDown();
        }
        join(started);
        check(threads.getPeakThreadCount() >= count, "the peak should stay at " + count);
        await(() -> {
            threads.resetPeakThreadCount();
            return threads.getPeakThreadCount() <= count - ALL / 2;
        }, "the peak should be the number of threads after the reset");
        CountDownLatch next = new CountDownLatch(1);
        started = start(next);
        try {
            int again = threads.getThreadCount();
            check(threads.getPeakThreadCount() >= again, "the peak should rise again");
        } finally {
            next.countDown();
        }
        join(started);
    }

    /**
     * A thread of .NET only gets a Thread object when it asks for one.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldCountThreadsWithoutThreadObject() throws Throwable {
        cli.System.Threading.ManualResetEvent stop = new cli.System.Threading.ManualResetEvent(false);
        int count;
        long started;
        try {
            for (int i = 0; i < ALL; i++) {
                cli.System.Threading.Thread thread = new cli.System.Threading.Thread(new cli.System.Threading.ThreadStart(new cli.System.Threading.ThreadStart.Method() {
                    public void Invoke() {
                        stop.WaitOne();
                    }
                }));
                thread.set_IsBackground(true);
                thread.Start();
            }
            count = threads.getThreadCount();
            check(count >= ALL, "should count threads that wait");
            check(threads.getDaemonThreadCount() >= ALL, "should count background threads as daemon threads");
            check(threads.getPeakThreadCount() >= count, "the peak should be at least " + count);
            // the numbers of Thread objects go up by one, so this is how many there have been
            long objects = new Thread().getId();
            started = threads.getTotalStartedThreadCount();
            check(started >= objects + ALL, "should count threads that were started besides " + objects + " Thread objects");
        } finally {
            stop.Set();
        }
        await(() -> threads.getThreadCount() <= count - ALL / 2, "should not count threads that have ended");
        check(threads.getTotalStartedThreadCount() >= started, "should still count threads that have ended as started");
    }

    /**
     * Each class loader gets a proxy class of its own.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void classCountsShouldFollowTheClasses() throws Throwable {
        ClassLoadingMXBean classes = ManagementFactory.getClassLoadingMXBean();
        long before = classes.getTotalLoadedClassCount();
        for (int i = 0; i < 2; i++)
            Proxy.getProxyClass(new URLClassLoader(new URL[0], PlatformBeanCountTests.class.getClassLoader()), Runnable.class);
        long after = classes.getTotalLoadedClassCount();
        if (after < before + 2)
            throw new AssertionError("expected at least " + (before + 2) + " loaded classes, but got " + after);
        long unloaded = classes.getUnloadedClassCount();
        if (unloaded < 0)
            throw new AssertionError(unloaded + " classes were unloaded");
        if (classes.getLoadedClassCount() < 2)
            throw new AssertionError("only " + classes.getLoadedClassCount() + " classes are loaded");
    }

}
