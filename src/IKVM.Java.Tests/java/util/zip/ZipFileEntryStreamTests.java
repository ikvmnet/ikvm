package ikvm.tests.java.java.util.zip;

import java.io.ByteArrayOutputStream;
import java.io.EOFException;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.lang.reflect.Field;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.file.Files;
import java.util.Random;
import java.util.zip.CRC32;
import java.util.zip.Inflater;
import java.util.zip.InflaterInputStream;
import java.util.zip.ZipEntry;
import java.util.zip.ZipFile;
import java.util.zip.ZipOutputStream;

/**
 * The streams that ZipFile returns for the entries of an archive.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ZipFileEntryStreamTests {

    static final int[] METHODS = { ZipEntry.STORED, ZipEntry.DEFLATED };

    /**
     * Makes data that become only a little smaller when they are compressed.
     */
    static byte[] createData(int length) {
        byte[] data = new byte[length];
        new Random(length).nextBytes(data);
        for (int i = 0; i < length; i += 10)
            data[i] = 0;
        return data;
    }

    /**
     * Makes an archive with one entry, "entry".
     */
    static byte[] createZip(int method, byte[] data) throws IOException {
        CRC32 crc = new CRC32();
        crc.update(data);
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        try (ZipOutputStream zip = new ZipOutputStream(bytes)) {
            ZipEntry entry = new ZipEntry("entry");
            entry.setMethod(method);
            entry.setSize(data.length);
            entry.setCrc(crc.getValue());
            zip.putNextEntry(entry);
            zip.write(data);
            zip.closeEntry();
        }
        return bytes.toByteArray();
    }

    static File write(byte[] zip) throws IOException {
        File file = File.createTempFile("ZipFileEntryStreamTests", ".zip");
        Files.write(file.toPath(), zip);
        return file;
    }

    /**
     * Changes a number in the central directory of an archive without a comment.
     */
    static void setInDirectory(byte[] zip, int offset, int value) {
        ByteBuffer buf = ByteBuffer.wrap(zip).order(ByteOrder.LITTLE_ENDIAN);
        buf.putInt(buf.getInt(zip.length - ZipFile.ENDHDR + ZipFile.ENDOFF) + offset, value);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void availableShouldBeWhatIsLeft() throws Throwable {
        for (int method : METHODS) {
            File file = write(createZip(method, createData(5000)));
            try (ZipFile zip = new ZipFile(file)) {
                InputStream in = zip.getInputStream(zip.getEntry("entry"));
                for (int left = 5000; left > 0; left -= 100) {
                    if (in.available() != left)
                        throw new AssertionError("expected " + left + ", but got " + in.available());
                    byte[] buf = new byte[100];
                    for (int n = 0; n < buf.length; )
                        n += in.read(buf, n, buf.length - n);
                }
                if (in.available() != 0)
                    throw new AssertionError("expected 0 at the end, but got " + in.available());
                in.close();
                if (in.available() != 0)
                    throw new AssertionError("expected 0 after close, but got " + in.available());
            } finally {
                file.delete();
            }
        }
    }

    /**
     * An entry can be larger than an int. Here only the directory says so.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void availableShouldNotBeNegativeForLargeEntry() throws Throwable {
        byte[] zipped = createZip(ZipEntry.DEFLATED, createData(5000));
        setInDirectory(zipped, ZipFile.CENLEN, (int) 3000000000L);
        File file = write(zipped);
        try (ZipFile zip = new ZipFile(file)) {
            InputStream in = zip.getInputStream(zip.getEntry("entry"));
            if (in.available() != Integer.MAX_VALUE)
                throw new AssertionError("expected " + Integer.MAX_VALUE + ", but got " + in.available());
            in.read();
            if (in.available() != Integer.MAX_VALUE)
                throw new AssertionError("expected " + Integer.MAX_VALUE + ", but got " + in.available());
        } finally {
            file.delete();
        }
    }

    /**
     * An inflater has memory of its own, about 40 KB that the garbage collector doesn't know about. So it has to be freed
     * with the stream, or with the archive at the latest.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldFreeInflaterOfClosedStream() throws Throwable {
        Field field = InflaterInputStream.class.getDeclaredField("inf");
        field.setAccessible(true);
        File file = write(createZip(ZipEntry.DEFLATED, createData(5000)));
        try {
            Inflater inflater;
            try (ZipFile zip = new ZipFile(file)) {
                InputStream in = zip.getInputStream(zip.getEntry("entry"));
                inflater = (Inflater) field.get(in);
                in.read();
                in.close();
                in.close();
            }
            int read;
            try {
                read = inflater.getTotalOut();
            } catch (NullPointerException expected) {
                return;
            }
            throw new AssertionError("the inflater can still be used, it has written " + read + " bytes");
        } finally {
            file.delete();
        }
    }

    /**
     * If the compressed data are cut off, there is always the same exception, wherever the end is.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldFailAtTheEndOfTruncatedEntry() throws Throwable {
        byte[] zipped = createZip(ZipEntry.DEFLATED, createData(5000));
        File file = write(zipped);
        try {
            for (int length = 960; length < 1060; length++) {
                setInDirectory(zipped, ZipFile.CENSIZ, length);
                Files.write(file.toPath(), zipped);
                try (ZipFile zip = new ZipFile(file); InputStream in = zip.getInputStream(zip.getEntry("entry"))) {
                    byte[] buf = new byte[512];
                    int read = 0;
                    try {
                        for (int n; (n = in.read(buf, 0, buf.length)) != -1; )
                            read += n;
                    } catch (EOFException expected) {
                        continue;
                    }
                    throw new AssertionError("read " + read + " bytes of the entry with " + length + " bytes of compressed data");
                }
            }
        } finally {
            file.delete();
        }
    }

}
