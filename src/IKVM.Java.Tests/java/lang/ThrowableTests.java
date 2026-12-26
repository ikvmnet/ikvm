package ikvm.tests.java.java.lang;

/**
 * Java code can catch a .NET exception by its own type. That has to work however often the same object is thrown.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ThrowableTests {

    static class Failing {

        static int zero;
        static int value = 1 / zero;

        static void touch() throws Throwable {

        }

    }

    static void parse(String s) throws Throwable {
        cli.System.Int32.Parse(s);
    }

    static int divide(int a, int b) throws Throwable {
        return a / b;
    }

    static Throwable useFailing() throws Throwable {
        try {
            Failing.touch();
        } catch (cli.System.TypeInitializationException e) {
            return e;
        }

        throw new AssertionError("expected cli.System.TypeInitializationException");
    }

    static void assertSame(Throwable expected, Throwable actual) {
        if (expected != actual)
            throw new AssertionError("expected the same exception, but got: " + expected + " and " + actual);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCatchDotNetExceptionAgainAfterRethrow() throws Throwable {
        Throwable first = null;

        try {
            try {
                parse("text");
            } catch (cli.System.FormatException e) {
                first = e;
                throw e;
            }
        } catch (cli.System.Exception e) {
            assertSame(first, e);
            return;
        }

        throw new AssertionError("expected cli.System.FormatException");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCatchDotNetExceptionCreatedByJava() throws Throwable {
        cli.System.Exception created = new cli.System.InvalidOperationException();

        try {
            throw created;
        } catch (cli.System.Exception e) {
            assertSame(created, e);
        }
    }

    /**
     * .NET throws the same object each time a class that can't be initialized is used.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCatchTypeInitializationExceptionEachTime() throws Throwable {
        Throwable first = useFailing();
        assertSame(first, useFailing());
    }

    /**
     * A java.lang.ArithmeticException stands for the .NET exception until a handler asks for the .NET exception itself.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCatchDotNetExceptionAfterItsJavaException() throws Throwable {
        Throwable second = null;

        try {
            try {
                try {
                    divide(1, 0);
                } catch (ArithmeticException e) {
                    throw e;
                }
            } catch (cli.System.DivideByZeroException e) {
                second = e;
                throw e;
            }
        } catch (Throwable e) {
            assertSame(second, e);
            return;
        }

        throw new AssertionError("expected cli.System.DivideByZeroException");
    }

}
