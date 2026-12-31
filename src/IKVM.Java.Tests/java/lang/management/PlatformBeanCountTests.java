package ikvm.tests.java.java.lang.management;

import java.lang.management.ClassLoadingMXBean;
import java.lang.management.ManagementFactory;
import java.lang.management.ThreadMXBean;
import java.lang.reflect.Proxy;
import java.net.URL;
import java.net.URLClassLoader;
import java.util.concurrent.CountDownLatch;

/**
 * The numbers of threads and classes that monitoring tools ask for. Other threads can start and end at any time, so the
 * tests take into account how many have started in the meantime.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class PlatformBeanCountTests {

    static final int DAEMONS = 3;
    static final int OTHERS = 2;

    static final ThreadMXBean threads = ManagementFactory.getThreadMXBean();

    static void check(boolean condition, String message) {
        if (!condition)
            throw new AssertionError(message + ": " + threads.getThreadCount() + " threads, " + threads.getDaemonThreadCount() + " daemons, peak "
                + threads.getPeakThreadCount() + ", started " + threads.getTotalStartedThreadCount());
    }

    /**
     * Starts threads that wait for the latch.
     */
    static Thread[] start(CountDownLatch latch) {
        Thread[] started = new Thread[DAEMONS + OTHERS];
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
        long startedThen;
        try {
            count = threads.getThreadCount();
            daemons = threads.getDaemonThreadCount();
            startedThen = threads.getTotalStartedThreadCount();
            check(startedThen >= startedBefore + DAEMONS + OTHERS, "should count threads that were started");
            check(count >= DAEMONS + OTHERS, "should count threads that wait");
            check(daemons >= DAEMONS, "should count daemon threads");
            check(threads.getPeakThreadCount() >= count, "the peak should be at least " + count);
        } finally {
            latch.countDown();
        }
        join(started);
        // read the numbers of live threads first, so that every thread in them has been counted as started
        int countAfter = threads.getThreadCount();
        int daemonsAfter = threads.getDaemonThreadCount();
        long others = threads.getTotalStartedThreadCount() - startedThen;
        check(countAfter <= count - DAEMONS - OTHERS + others, "should not count threads that have ended");
        check(daemonsAfter <= daemons - DAEMONS + others, "should not count daemon threads that have ended");
        check(threads.getPeakThreadCount() >= count, "the peak should stay at " + count);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canResetPeakThreadCount() throws Throwable {
        CountDownLatch latch = new CountDownLatch(1);
        Thread[] started = start(latch);
        latch.countDown();
        join(started);
        long startedThen = threads.getTotalStartedThreadCount();
        threads.resetPeakThreadCount();
        int peak = threads.getPeakThreadCount();
        int count = threads.getThreadCount();
        long others = threads.getTotalStartedThreadCount() - startedThen;
        check(peak >= count - others, "the peak should be at least the number of threads");
        CountDownLatch next = new CountDownLatch(1);
        started = start(next);
        try {
            check(threads.getPeakThreadCount() >= threads.getThreadCount() - (threads.getTotalStartedThreadCount() - startedThen - DAEMONS - OTHERS), "the peak should rise again");
        } finally {
            next.countDown();
        }
        join(started);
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
