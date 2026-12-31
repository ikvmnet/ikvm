package ikvm.tests.java.java.util.zip;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.util.ArrayList;
import java.util.Arrays;
import java.util.Collections;
import java.util.List;
import java.util.function.Consumer;
import java.util.stream.Collectors;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;
import java.util.zip.ZipOutputStream;

/**
 * The entries that a ZipFile hands out belong to the caller. Whatever the caller does with them, the archive can be read
 * as before.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ZipFileEntriesTests {

    static final List<String> NAMES = Arrays.asList("c", "a", "b");

    static final byte[] DATA = new byte[20000];

    /**
     * Writes an archive with an entry for each name. The method of the entries is DEFLATED, but with a level that doesn't
     * make them smaller.
     */
    static File createZip() throws IOException {
        File file = File.createTempFile("ZipFileEntriesTests", ".zip");
        try (ZipOutputStream zip = new ZipOutputStream(new FileOutputStream(file))) {
            zip.setLevel(0);
            for (String name : NAMES) {
                zip.putNextEntry(new ZipEntry(name));
                zip.write(DATA);
                zip.closeEntry();
            }
        }
        return file;
    }

    static byte[] read(ZipFile zip, ZipEntry entry) throws IOException {
        ByteArrayOutputStream data = new ByteArrayOutputStream();
        byte[] buf = new byte[4096];
        try (InputStream in = zip.getInputStream(entry)) {
            for (int n; (n = in.read(buf)) != -1; )
                data.write(buf, 0, n);
        }
        return data.toByteArray();
    }

    /**
     * Does something with all entries of an archive, and reads them again.
     */
    static void checkUnchanged(Consumer<ZipFile> action) throws IOException {
        File file = createZip();
        try (ZipFile zip = new ZipFile(file)) {
            action.accept(zip);
            for (String name : NAMES) {
                ZipEntry entry = zip.getEntry(name);
                if (entry.getMethod() != ZipEntry.DEFLATED)
                    throw new AssertionError("the method of " + name + " has become " + entry.getMethod());
                if (entry.getComment() != null)
                    throw new AssertionError("the comment of " + name + " has become " + entry.getComment());
                byte[] data = read(zip, entry);
                if (!Arrays.equals(DATA, data))
                    throw new AssertionError("read " + data.length + " wrong bytes for " + name);
            }
        } finally {
            file.delete();
        }
    }

    static void change(ZipEntry entry) {
        entry.setMethod(ZipEntry.STORED);
        entry.setComment("changed");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canChangeEntriesOfStream() throws Throwable {
        checkUnchanged(zip -> zip.stream().forEach(ZipFileEntriesTests::change));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canChangeEntriesOfEnumeration() throws Throwable {
        checkUnchanged(zip -> Collections.list(zip.entries()).forEach(ZipFileEntriesTests::change));
    }

    /**
     * The usual way to copy an archive puts the entries of the old one into the new one. ZipOutputStream then changes their
     * compressed size to the one that they have there, which is smaller here.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canReadArchiveAfterCopyingItsEntries() throws Throwable {
        checkUnchanged(zip -> {
            try (ZipOutputStream copy = new ZipOutputStream(new ByteArrayOutputStream())) {
                for (ZipEntry entry : zip.stream().collect(Collectors.toList())) {
                    byte[] data = read(zip, entry);
                    entry.setCompressedSize(-1);
                    copy.putNextEntry(entry);
                    copy.write(data);
                    copy.closeEntry();
                }
            } catch (IOException e) {
                throw new AssertionError("can't copy the archive", e);
            }
        });
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void streamShouldKeepTheOrderOfTheEntries() throws Throwable {
        File file = createZip();
        try (ZipFile zip = new ZipFile(file)) {
            List<String> names = zip.stream().map(ZipEntry::getName).collect(Collectors.toList());
            if (!names.equals(NAMES))
                throw new AssertionError("expected " + NAMES + ", but got " + names);
            List<String> enumerated = new ArrayList<>();
            for (ZipEntry entry : Collections.list(zip.entries()))
                enumerated.add(entry.getName());
            if (!enumerated.equals(NAMES))
                throw new AssertionError("expected " + NAMES + ", but got " + enumerated);
            if (zip.stream().count() != NAMES.size())
                throw new AssertionError("expected " + NAMES.size() + " entries, but got " + zip.stream().count());
        } finally {
            file.delete();
        }
    }

}
