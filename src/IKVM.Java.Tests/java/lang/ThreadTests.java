package ikvm.tests.java.java.lang;

import java.lang.*;
import java.util.*;
import java.util.concurrent.atomic.AtomicBoolean;

@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ThreadTests {
    
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canPrintStackTrace() throws Throwable {
        for (StackTraceElement ste : Thread.currentThread().getStackTrace()) {
            System.out.println(ste + "\n");
        }
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void holdsLockShouldTellWhetherThisThreadHoldsTheLock() throws Throwable {
        Object lock = new Object();
        if (Thread.holdsLock(lock))
            throw new AssertionError("nobody holds the lock");
        synchronized (lock) {
            if (!Thread.holdsLock(lock))
                throw new AssertionError("this thread holds the lock");
            AtomicBoolean other = new AtomicBoolean();
            Thread thread = new Thread(() -> other.set(Thread.holdsLock(lock)));
            thread.start();
            thread.join();
            if (other.get())
                throw new AssertionError("the other thread doesn't hold the lock");
        }
        if (Thread.holdsLock(lock))
            throw new AssertionError("nobody holds the lock any more");
        try {
            Thread.holdsLock(null);
        } catch (NullPointerException expected) {
            return;
        }
        throw new AssertionError("expected a NullPointerException");
    }

    /**
     * Asking who holds a lock changes nothing for a thread that waits for a notification.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void holdsLockShouldNotWakeWaitingThread() throws Throwable {
        Object lock = new Object();
        AtomicBoolean woken = new AtomicBoolean();
        Thread waiter = new Thread(() -> {
            synchronized (lock) {
                try {
                    lock.wait();
                    woken.set(true);
                } catch (InterruptedException e) {
                    // the end of the test
                }
            }
        });
        waiter.setDaemon(true);
        waiter.start();
        while (waiter.getState() != Thread.State.WAITING)
            Thread.sleep(10);
        synchronized (lock) {
            Thread.holdsLock(lock);
        }
        waiter.join(500);
        waiter.interrupt();
        waiter.join();
        if (woken.get())
            throw new AssertionError("holdsLock woke the thread that waits");
    }

}
