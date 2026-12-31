package ikvm.tests.java.java.util.zip;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.security.Permission;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;
import java.util.zip.ZipOutputStream;

/**
 * With OPEN_DELETE, an archive is a temporary file that goes away by itself. The JDK opens the archives that it downloads
 * for <code>jar:</code> URLs that way.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ZipFileDeleteTests {

    static File createZip() throws IOException {
        File file = File.createTempFile("ZipFileDeleteTests", ".zip");
        try (ZipOutputStream zip = new ZipOutputStream(new FileOutputStream(file))) {
            zip.putNextEntry(new ZipEntry("entry"));
            zip.write(42);
            zip.closeEntry();
        }
        return file;
    }

    static void checkReadable(ZipFile zip) throws IOException {
        try (InputStream in = zip.getInputStream(zip.getEntry("entry"))) {
            int b = in.read();
            if (b != 42)
                throw new AssertionError("read " + b);
        }
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldDeleteFileOfClosedArchive() throws Throwable {
        File file = createZip();
        try (ZipFile zip = new ZipFile(file, ZipFile.OPEN_READ | ZipFile.OPEN_DELETE)) {
            checkReadable(zip);
        }
        if (file.exists())
            throw new AssertionError(file + " is still there");
    }

    /**
     * Windows doesn't delete a file that is also open somewhere else. The archive can be read all the same.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canOpenArchiveThatIsAlreadyOpen() throws Throwable {
        File file = createZip();
        try (ZipFile first = new ZipFile(file)) {
            try (ZipFile second = new ZipFile(file, ZipFile.OPEN_READ | ZipFile.OPEN_DELETE)) {
                checkReadable(second);
                checkReadable(first);
            }
            checkReadable(first);
        } finally {
            file.delete();
        }
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldAskWhetherTheFileMayBeDeleted() throws Throwable {
        File file = createZip();
        SecurityManager manager = System.getSecurityManager();
        System.setSecurityManager(new SecurityManager() {

            @Override
            public void checkPermission(Permission permission) {

            }

            @Override
            public void checkDelete(String path) {
                if (path.equals(file.getPath()))
                    throw new SecurityException(path);
            }

        });
        try {
            new ZipFile(file, ZipFile.OPEN_READ | ZipFile.OPEN_DELETE).close();
        } catch (SecurityException expected) {
            if (!file.exists())
                throw new AssertionError(file + " was deleted");
            return;
        } finally {
            System.setSecurityManager(manager);
            file.delete();
        }
        throw new AssertionError("the archive was opened without asking");
    }

}
