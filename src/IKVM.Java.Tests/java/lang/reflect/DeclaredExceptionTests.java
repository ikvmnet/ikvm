package ikvm.tests.java.java.lang.reflect;

import java.io.*;
import java.lang.reflect.*;
import java.util.Arrays;

/**
 * Methods and constructors declare the exceptions that they throw, and reflection returns them. .NET has nothing like it, so
 * ikvmc keeps them in an attribute.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class DeclaredExceptionTests {

    public interface Source {

        int read() throws IOException, InterruptedException;

        void close();

    }

    static class FileSource {

        FileSource(String name) throws FileNotFoundException {

        }

    }

    static void assertExceptions(Executable executable, Class<?>... expected) {
        Class<?>[] actual = executable.getExceptionTypes();
        if (!Arrays.equals(actual, expected))
            throw new AssertionError("expected " + Arrays.toString(expected) + ", but got " + Arrays.toString(actual));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void methodReturnsDeclaredExceptions() throws Exception {
        assertExceptions(Source.class.getMethod("read"), IOException.class, InterruptedException.class);
        assertExceptions(Source.class.getMethod("close"));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void constructorReturnsDeclaredExceptions() throws Exception {
        assertExceptions(FileSource.class.getDeclaredConstructor(String.class), FileNotFoundException.class);
    }

    /**
     * A proxy passes on a checked exception only if the interface declares it. Otherwise it arrives as the cause of an
     * UndeclaredThrowableException.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void proxyPassesOnDeclaredException() throws Exception {
        InvocationHandler handler = (proxy, method, arguments) -> {
            throw new FileNotFoundException();
        };

        Source source = (Source) Proxy.newProxyInstance(Source.class.getClassLoader(), new Class<?>[] { Source.class }, handler);
        try {
            source.read();
        } catch (FileNotFoundException e) {
            return;
        }

        throw new AssertionError("expected a FileNotFoundException");
    }

}
