package ikvm.tests.java.java.lang.ref;

import java.lang.ref.PhantomReference;
import java.lang.ref.Reference;
import java.lang.ref.ReferenceQueue;
import java.lang.ref.SoftReference;
import java.lang.ref.WeakReference;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.concurrent.BlockingQueue;
import java.util.concurrent.LinkedBlockingQueue;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicInteger;

import sun.misc.Cleaner;

/**
 * References that the program clears. The garbage collector doesn't put them into their queue, but the program still can.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ReferenceQueueTests {

    static void collect() {
        System.gc();
        System.runFinalization();
    }

    /**
     * Waits for a reference, but not forever if none comes.
     */
    static Reference<?> remove(ReferenceQueue<?> queue, int rounds) throws InterruptedException {
        for (int i = 0; i < rounds; i++) {
            collect();
            Reference<?> reference = queue.remove(100);
            if (reference != null)
                return reference;
        }
        return null;
    }

    /**
     * An object that stays in use.
     */
    static final Object USED = new Object();

    /**
     * Asks its references in the finalizer whether they are enqueued. .NET has finalized the weak references behind them
     * by then, so they no longer know whether their object is alive.
     */
    static class Owner {

        private final List<Reference<?>> references;
        private final boolean clear;
        private final BlockingQueue<List<Reference<?>>> enqueued;

        Owner(ReferenceQueue<Object> queue, boolean clear, BlockingQueue<List<Reference<?>>> enqueued) {
            this.references = Arrays.asList(new WeakReference<>(USED, queue), new SoftReference<>(USED, queue), new PhantomReference<>(USED, queue));
            this.clear = clear;
            this.enqueued = enqueued;
        }

        @Override
        protected void finalize() {
            List<Reference<?>> found = new ArrayList<>();
            for (Reference<?> reference : references) {
                if (clear)
                    reference.clear();
                if (reference.isEnqueued())
                    found.add(reference);
            }
            enqueued.add(found);
        }

    }

    static void newOwner(ReferenceQueue<Object> queue, boolean clear, BlockingQueue<List<Reference<?>>> enqueued) {
        new Owner(queue, clear, enqueued);
    }

    static void assertNotEnqueuedInFinalizer(boolean clear) throws InterruptedException {
        ReferenceQueue<Object> queue = new ReferenceQueue<>();
        BlockingQueue<List<Reference<?>>> enqueued = new LinkedBlockingQueue<>();
        newOwner(queue, clear, enqueued);
        List<Reference<?>> found = null;
        for (int i = 0; i < 50 && found == null; i++) {
            collect();
            found = enqueued.poll(100, TimeUnit.MILLISECONDS);
        }
        if (!Collections.emptyList().equals(found))
            throw new AssertionError("expected no reference that says that it is enqueued, but got " + found);
        assertSame(null, queue.poll());
    }

    static void assertSame(Object expected, Object actual) {
        if (expected != actual)
            throw new AssertionError("expected " + expected + ", but got " + actual);
    }

    // The referents are made and looked at in methods of their own, so that no variable keeps them.

    static WeakReference<Object> newWeakReference(ReferenceQueue<Object> queue) {
        return new WeakReference<>(new Object(), queue);
    }

    static List<Reference<?>> newReferences(ReferenceQueue<Object> queue) {
        List<Reference<?>> references = new ArrayList<>();
        for (int i = 0; i < 10; i++) {
            references.add(newWeakReference(queue));
            references.add(new SoftReference<>(new Object(), queue));
            references.add(new PhantomReference<>(new Object(), queue));
        }
        return references;
    }

    static boolean isCleared(Reference<?> reference) {
        return reference.get() == null;
    }

    static Cleaner newCleaner(Runnable action) {
        return Cleaner.create(new Object(), action);
    }

    /**
     * A program clears a reference when it no longer wants to hear about its object, for example because it has released
     * a handle itself. If the queue returned the reference all the same, the handle would be released twice.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldNotReturnReferencesThatTheProgramCleared() throws Throwable {
        ReferenceQueue<Object> queue = new ReferenceQueue<>();
        List<Reference<?>> references = newReferences(queue);
        for (Reference<?> reference : references)
            reference.clear();
        assertSame(null, remove(queue, 3));
        for (Reference<?> reference : references)
            if (reference.isEnqueued())
                throw new AssertionError(reference + " says that it is enqueued");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldNotBeEnqueuedAfterClear() {
        for (Reference<?> reference : newReferences(new ReferenceQueue<>())) {
            reference.clear();
            if (reference.isEnqueued())
                throw new AssertionError(reference + " says that it is enqueued");
        }
    }

    /**
     * The other references of the queue still have to come.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldReturnReferencesNextToClearedOnes() throws Throwable {
        ReferenceQueue<Object> queue = new ReferenceQueue<>();
        WeakReference<Object> first = newWeakReference(queue);
        WeakReference<Object> second = newWeakReference(queue);
        WeakReference<Object> third = newWeakReference(queue);
        second.clear();
        List<Object> returned = new ArrayList<>();
        returned.add(remove(queue, 50));
        returned.add(remove(queue, 50));
        if (!returned.contains(first) || !returned.contains(third))
            throw new AssertionError("expected " + first + " and " + third + ", but got " + returned);
        assertSame(null, remove(queue, 3));
    }

    /**
     * clear() doesn't end the registration with the queue.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canEnqueueClearedReference() {
        for (Reference<?> reference : newReferences(new ReferenceQueue<>())) {
            reference.clear();
            if (!reference.enqueue())
                throw new AssertionError(reference + " wasn't enqueued");
            if (!reference.isEnqueued())
                throw new AssertionError(reference + " says that it isn't enqueued");
            if (reference.enqueue())
                throw new AssertionError(reference + " was enqueued twice");
        }
    }

    /**
     * The same after the queue has looked for references that the garbage collector has cleared.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canEnqueueClearedReferenceAfterPoll() {
        ReferenceQueue<Object> queue = new ReferenceQueue<>();
        WeakReference<Object> reference = newWeakReference(queue);
        reference.clear();
        assertSame(null, queue.poll());
        if (!reference.enqueue())
            throw new AssertionError("the reference wasn't enqueued");
        assertSame(reference, queue.poll());
        assertSame(null, queue.poll());
        if (reference.enqueue())
            throw new AssertionError("the reference was enqueued twice");
    }

    /**
     * Here the garbage collector was first, so the queue has to return the reference.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldReturnReferenceThatIsClearedTooLate() throws Throwable {
        ReferenceQueue<Object> queue = new ReferenceQueue<>();
        WeakReference<Object> reference = newWeakReference(queue);
        for (int i = 0; i < 50 && !isCleared(reference); i++)
            collect();
        if (!isCleared(reference))
            throw new AssertionError("the object is still there");
        reference.clear();
        assertSame(reference, remove(queue, 50));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldNotBeEnqueuedAfterClearInFinalizer() throws Throwable {
        assertNotEnqueuedInFinalizer(true);
    }

    /**
     * The object is still in use, so the queue must not get a reference to it.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldNotBeEnqueuedInFinalizerWhileObjectIsInUse() throws Throwable {
        assertNotEnqueuedInFinalizer(false);
    }

    /**
     * A Cleaner is a reference whose action the garbage collector runs instead of putting it into a queue.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldNotRunCleanerThatTheProgramCleared() throws Throwable {
        AtomicInteger cleared = new AtomicInteger();
        AtomicInteger kept = new AtomicInteger();
        newCleaner(cleared::incrementAndGet).clear();
        newCleaner(kept::incrementAndGet);
        for (int i = 0; i < 50 && kept.get() == 0; i++) {
            collect();
            Thread.sleep(100);
        }
        if (kept.get() != 1)
            throw new AssertionError("the action of the other cleaner ran " + kept.get() + " times");
        if (cleared.get() != 0)
            throw new AssertionError("the action of the cleared cleaner ran");
    }

}
