package ikvm.tests.java.java.lang.reflect;

import java.lang.reflect.*;

/**
 * Constructor.newInstance wraps what the constructor throws in an InvocationTargetException, but not the error of a class that
 * can't be initialized.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ConstructorTests {

    static class FailingInitializer {

        static int zero;
        static int value = 1 / zero;

        FailingInitializer(int i) {

        }

    }

    static class FailingConstructor {

        static class Cause {

            static int zero;
            static int value = 1 / zero;

            static void touch() {

            }

        }

        FailingConstructor(int i) {
            Cause.touch();
        }

    }

    static Throwable getError(Constructor<?> constructor, Object... args) throws Exception {
        try {
            constructor.newInstance(args);
        } catch (Error e) {
            return e;
        } catch (InvocationTargetException e) {
            return e;
        }

        throw new AssertionError("expected an error");
    }

    static void assertType(Class<?> expected, Throwable actual) {
        if (actual.getClass() != expected)
            throw new AssertionError("expected " + expected.getName() + ", but got: " + actual);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void newInstanceWrapsOnlyErrorsOfTheConstructor() throws Throwable {
        Constructor<?> failingInitializer = FailingInitializer.class.getDeclaredConstructor(int.class);
        assertType(ExceptionInInitializerError.class, getError(failingInitializer, 1));
        assertType(NoClassDefFoundError.class, getError(failingInitializer, 1));

        Constructor<?> failingConstructor = FailingConstructor.class.getDeclaredConstructor(int.class);
        Throwable error = getError(failingConstructor, 1);
        assertType(InvocationTargetException.class, error);
        assertType(ExceptionInInitializerError.class, error.getCause());
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void newInstanceDoesNotWrapInitializerErrorOfPublicClass() throws Throwable {
        Constructor<?> constructor = PublicClassWithFailingInitializer.class.getConstructor();
        assertType(ExceptionInInitializerError.class, getError(constructor));
        assertType(NoClassDefFoundError.class, getError(constructor));
    }

}
