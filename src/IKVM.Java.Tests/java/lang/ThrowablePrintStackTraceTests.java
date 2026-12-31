package ikvm.tests.java.java.lang;

import java.io.PrintWriter;
import java.io.StringWriter;

/**
 * Exceptions can refer to each other in a circle. printStackTrace then names the exception that it has printed before,
 * and says whether it is a cause or a suppressed exception.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ThrowablePrintStackTraceTests {

    /**
     * Checks that the stack trace of the exception has the line.
     */
    static void assertPrints(String line, Throwable exception) {
        StringWriter out = new StringWriter();
        exception.printStackTrace(new PrintWriter(out, true));
        for (String printed : out.toString().split("\\r?\\n"))
            if (printed.equals(line))
                return;

        throw new AssertionError("expected the line \"" + line + "\" in:\n" + out);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canPrintCircularCause() throws Throwable {
        Exception exception = new Exception("exception");
        exception.initCause(new Exception("cause", exception));
        assertPrints("Caused by: [CIRCULAR REFERENCE: java.lang.Exception: exception]", exception);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canPrintCircularSuppressedException() throws Throwable {
        Exception exception = new Exception("exception");
        Exception suppressed = new Exception("suppressed");
        exception.addSuppressed(suppressed);
        suppressed.addSuppressed(exception);
        assertPrints("\t\tSuppressed: [CIRCULAR REFERENCE: java.lang.Exception: exception]", exception);
    }

}
