package ikvm.tests.java.java.lang.ref;

import java.lang.ref.PhantomReference;
import java.lang.ref.Reference;
import java.lang.ref.ReferenceQueue;
import java.lang.ref.SoftReference;
import java.lang.ref.WeakReference;
import java.util.ArrayList;
import java.util.List;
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
