package ikvm.tests.java.java.lang;

@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ExceptionInInitializerErrorTests {

    static class First {

        static class Holder {

            static int zero;
            static int value = 1 / zero;

            static void touch() {

            }

        }

    }

    static class Second {

        static class Holder {

            static String none;
            static int value = none.length();

            static void touch() {

            }

        }

    }

    static class Cause {

        static int zero;
        static int value = 1 / zero;

        static void touch() {

        }

    }

    static class Dependent {

        static {
            Cause.touch();
        }

        static void touch() {

        }

    }

    static void checkFirstUse(Runnable use, String cause) {
        try {
            use.run();
        } catch (ExceptionInInitializerError e) {
            if (!String.valueOf(e.getMessage()).contains(cause))
                throw new AssertionError("expected " + cause + " as the reason, but got: " + e.getMessage());

            return;
        }

        throw new AssertionError("expected ExceptionInInitializerError");
    }

    static void checkLaterUse(Runnable use) {
        try {
            use.run();
        } catch (NoClassDefFoundError e) {
            return;
        }

        throw new AssertionError("expected NoClassDefFoundError");
    }

    /**
     * Both Holder classes are compiled to nested .NET types, and .NET reports a failed nested type by its simple name alone.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void nestedClassesWithTheSameNameFailIndependently() throws Throwable {
        checkFirstUse(() -> First.Holder.touch(), "java.lang.ArithmeticException");
        checkFirstUse(() -> Second.Holder.touch(), "java.lang.NullPointerException");
        checkLaterUse(() -> First.Holder.touch());
        checkLaterUse(() -> Second.Holder.touch());
    }

    /**
     * Dependent fails because of Cause. The first handler that gets to see the error doesn't match, so the next one has to find
     * it as if it was the first.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void handlerThatDoesNotMatchLeavesTheErrorToTheNextOne() throws Throwable {
        checkFirstUse(() -> {
            try {
                Dependent.touch();
            } catch (RuntimeException e) {
                throw new AssertionError("the wrong handler caught " + e);
            }
        }, "java.lang.ArithmeticException");
        checkLaterUse(() -> Dependent.touch());
        checkLaterUse(() -> Cause.touch());
    }

}
