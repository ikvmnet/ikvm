package ikvm.tests.java.java.lang;

import java.io.Serializable;

/**
 * Clones arrays of interfaces that .NET types such as System.String only have for Java. For .NET those are arrays of
 * objects. The clone has to have the same class as the array.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ArrayCloneTests {

    static void checkClass(Object clone, Class<?> expected) {
        if (clone.getClass() != expected)
            throw new AssertionError("expected " + expected + ", but got " + clone.getClass());
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCloneCharSequences() {
        CharSequence[] copy = new CharSequence[] { "a", "b" }.clone();
        checkClass(copy, CharSequence[].class);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCloneSerializables() {
        Serializable[] copy = new Serializable[] { "a" }.clone();
        checkClass(copy, Serializable[].class);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCloneCloneables() {
        Cloneable[] copy = new Cloneable[] { new int[0] }.clone();
        checkClass(copy, Cloneable[].class);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCloneArraysOfCharSequences() {
        CharSequence[][] copy = new CharSequence[][] { { "a" } }.clone();
        checkClass(copy, CharSequence[][].class);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCloneCharSequencesAsObjects() {
        Object[] array = new CharSequence[1];
        checkClass(array.clone(), CharSequence[].class);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCloneOtherArrays() {
        checkClass(new Object[1].clone(), Object[].class);
        checkClass(new String[1].clone(), String[].class);
        checkClass(new int[1].clone(), int[].class);
    }

}
