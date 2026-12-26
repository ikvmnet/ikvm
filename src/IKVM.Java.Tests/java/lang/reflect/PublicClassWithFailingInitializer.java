package ikvm.tests.java.java.lang.reflect;

/**
 * Used by {@link ConstructorTests}. The runtime has a path of its own for public classes with a public constructor that takes
 * no arguments, and a nested class doesn't get there.
 */
public class PublicClassWithFailingInitializer {

    static int zero;
    static int value = 1 / zero;

    public PublicClassWithFailingInitializer() {

    }

}
