package ikvm.tests.java.java.lang;

import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.ObjectInputStream;
import java.io.ObjectOutputStream;
import java.io.OutputStream;
import java.io.Serializable;
import java.io.StreamCorruptedException;
import java.util.AbstractList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;

/**
 * A stream can have anything in it for the fields of an exception, so Throwable has to validate them.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ThrowableSerializationTests {

    /**
     * Writes another object in place of the first one that has a certain type.
     */
    static class ReplacingObjectOutputStream extends ObjectOutputStream {

        final Class<?> type;
        final Object replacement;
        boolean replaced;

        ReplacingObjectOutputStream(OutputStream out, Class<?> type, Object replacement) throws IOException {
            super(out);
            this.type = type;
            this.replacement = replacement;
            enableReplaceObject(true);
        }

        @Override
        protected Object replaceObject(Object obj) {
            if (replaced || !type.isInstance(obj))
                return obj;

            replaced = true;
            return replacement;
        }

    }

    /**
     * A list that isn't part of the class library.
     */
    static class ForeignList extends AbstractList<Throwable> implements Serializable {

        static boolean used;

        @Override
        public int size() {
            used = true;
            return 1;
        }

        @Override
        public Throwable get(int index) {
            used = true;
            return new Exception("foreign");
        }

    }

    /**
     * A list that reports a wrong size.
     */
    static class NegativeList extends ForeignList {

        @Override
        public int size() {
            return -1;
        }

    }

    /**
     * An exception that can do without suppressed exceptions and without a stack trace.
     */
    static class ConfigurableException extends Exception {

        ConfigurableException(boolean enableSuppression, boolean writableStackTrace) {
            super("configurable", null, enableSuppression, writableStackTrace);
        }

    }

    /**
     * Writes and reads the object, with another one in place of the first that has the type.
     */
    @SuppressWarnings("unchecked")
    static <T> T copy(T obj, Class<?> type, Object replacement) throws IOException, ClassNotFoundException {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        try (ObjectOutputStream out = new ReplacingObjectOutputStream(bytes, type, replacement)) {
            out.writeObject(obj);
        }
        try (ObjectInputStream in = new ObjectInputStream(new ByteArrayInputStream(bytes.toByteArray()))) {
            return (T) in.readObject();
        }
    }

    static <T> T copy(T obj) throws IOException, ClassNotFoundException {
        return copy(obj, Void.class, null);
    }

    static void assertEquals(Object expected, Object actual) {
        if (!expected.equals(actual))
            throw new AssertionError("expected " + expected + ", but got " + actual);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canReadSuppressedExceptions() throws Throwable {
        Exception exception = new Exception();
        exception.addSuppressed(new IOException("first"));
        exception.addSuppressed(new IOException("second"));

        Throwable[] suppressed = copy(exception).getSuppressed();
        assertEquals("[java.io.IOException: first, java.io.IOException: second]", Arrays.toString(suppressed));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canAddSuppressedExceptionToCopy() throws Throwable {
        Exception exception = copy(new Exception());
        exception.addSuppressed(new IOException());
        assertEquals(1, exception.getSuppressed().length);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldKeepSuppressionDisabledInCopy() throws Throwable {
        Exception exception = copy(new ConfigurableException(false, true));
        exception.addSuppressed(new IOException());
        assertEquals(0, exception.getSuppressed().length);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldKeepStackTraceUnwritableInCopy() throws Throwable {
        Exception exception = copy(new ConfigurableException(true, false));
        exception.setStackTrace(new Exception().getStackTrace());
        assertEquals(0, exception.getStackTrace().length);
    }

    /**
     * Java releases before 1.4 wrote no stack trace.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canReadExceptionWithoutStackTrace() throws Throwable {
        Exception exception = copy(new Exception(), StackTraceElement[].class, null);
        assertEquals(0, exception.getStackTrace().length);
        exception.setStackTrace(new StackTraceElement[] { new StackTraceElement("Class", "method", "File", 1) });
        assertEquals("Class.method(File:1)", exception.getStackTrace()[0].toString());
    }

    /**
     * Any class can be named in the stream as the list of suppressed exceptions. Its code must not run.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldRefuseSuppressedExceptionsInForeignList() throws Throwable {
        ForeignList.used = false;
        try {
            copy(new Exception(), List.class, new ForeignList());
        } catch (StreamCorruptedException expected) {
            assertEquals(false, ForeignList.used);
            return;
        }

        throw new AssertionError("expected a StreamCorruptedException");
    }

    /**
     * A list of the class library can get its size from another list.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldRefuseSuppressedExceptionsWithNegativeSize() throws Throwable {
        try {
            copy(new Exception(), List.class, Collections.unmodifiableList(new NegativeList()));
        } catch (StreamCorruptedException expected) {
            assertEquals("Negative list size reported.", expected.getMessage());
            return;
        }

        throw new AssertionError("expected a StreamCorruptedException");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldRefuseNullAsSuppressedException() throws Throwable {
        try {
            copy(new Exception(), List.class, Collections.singletonList(null));
        } catch (NullPointerException expected) {
            assertEquals("Cannot suppress a null exception.", expected.getMessage());
            return;
        }

        throw new AssertionError("expected a NullPointerException");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldRefuseExceptionThatSuppressesItself() throws Throwable {
        Exception exception = new Exception();
        try {
            copy(exception, List.class, Arrays.asList(exception));
        } catch (IllegalArgumentException expected) {
            return;
        }

        throw new AssertionError("expected an IllegalArgumentException");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldRefuseNullInStackTrace() throws Throwable {
        StackTraceElement element = new StackTraceElement("Class", "method", "File", 1);
        try {
            copy(new Exception(), StackTraceElement[].class, new StackTraceElement[] { element, null });
        } catch (NullPointerException expected) {
            return;
        }

        throw new AssertionError("expected a NullPointerException");
    }

    /**
     * Another object in the stream can refer to the array with the stack trace, and change it after it was validated.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldNotShareStackTraceWithStream() throws Throwable {
        StackTraceElement[] trace = { new StackTraceElement("Class", "method", "File", 1) };
        Object[] objects = copy(new Object[] { new Exception(), trace }, StackTraceElement[].class, trace);
        ((StackTraceElement[]) objects[1])[0] = null;
        assertEquals("[Class.method(File:1)]", Arrays.toString(((Exception) objects[0]).getStackTrace()));
    }

}
