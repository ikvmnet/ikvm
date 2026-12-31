package ikvm.tests.java.java.lang;

import java.io.*;
import java.util.concurrent.atomic.AtomicReferenceFieldUpdater;

/**
 * .NET types such as System.String only have the interface CharSequence for Java. For .NET a field of that type holds a value type with the
 * object in it.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class CharSequenceFieldTests {

    /**
     * A class with such fields, and an updater for one of them.
     */
    public static class Message implements Serializable {

        static final AtomicReferenceFieldUpdater<Message, CharSequence> UPDATER = AtomicReferenceFieldUpdater.newUpdater(Message.class, CharSequence.class, "volatileText");

        public CharSequence text = new StringBuilder("plain");
        public final CharSequence finalText = new StringBuilder("final");
        public volatile CharSequence volatileText = new StringBuilder("volatile");
        public CharSequence empty;

        public String toString() {
            return text + ", " + finalText + ", " + volatileText + ", " + empty;
        }

    }

    static void checkEquals(Object expected, Object actual) {
        if (!expected.equals(actual))
            throw new AssertionError("expected " + expected + ", but got " + actual);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canSerialize() throws Exception {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        ObjectOutputStream out = new ObjectOutputStream(bytes);
        out.writeObject(new Message());
        out.close();

        Object copy = new ObjectInputStream(new ByteArrayInputStream(bytes.toByteArray())).readObject();
        checkEquals("plain, final, volatile, null", copy.toString());
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canUpdateAtomically() {
        Message message = new Message();
        checkEquals("volatile", Message.UPDATER.get(message).toString());

        Message.UPDATER.set(message, "a");
        checkEquals(false, Message.UPDATER.compareAndSet(message, "b", "c"));
        checkEquals(true, Message.UPDATER.compareAndSet(message, "a", "b"));
        checkEquals("b", Message.UPDATER.getAndSet(message, "c"));
        checkEquals("c", message.volatileText);
    }

}
