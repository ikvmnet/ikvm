package ikvm.tests.java.java.util.zip;

import java.io.ByteArrayOutputStream;
import java.io.File;
import java.io.IOException;
import java.io.InputStream;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.zip.ZipEntry;
import java.util.zip.ZipException;
import java.util.zip.ZipFile;
import java.util.zip.ZipOutputStream;

/**
 * ZipFile starts with the records at the end of an archive. They say where the central directory is, and other programs
 * write them in other ways than ZipOutputStream.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ZipFileEndRecordTests {

    static final byte[] DATA = new byte[1000];

    static {
        Arrays.fill(DATA, (byte) 'a');
    }

    /**
     * Makes an archive with one entry, "entry". An extra field with 24 bytes of data goes into its central directory, for
     * the tests that need one.
     */
    static byte[] createZip(String comment) throws IOException {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        try (ZipOutputStream zip = new ZipOutputStream(bytes)) {
            if (comment != null)
                zip.setComment(comment);
            ZipEntry entry = new ZipEntry("entry");
            entry.setExtra(ByteBuffer.allocate(28).order(ByteOrder.LITTLE_ENDIAN).putShort((short) 0x5555).putShort((short) 24).array());
            zip.putNextEntry(entry);
            zip.write(DATA);
            zip.closeEntry();
        }
        return bytes.toByteArray();
    }

    static ByteBuffer buffer(byte[] zip) {
        return ByteBuffer.wrap(zip).order(ByteOrder.LITTLE_ENDIAN);
    }

    /**
     * Returns the position of the central directory of an archive without a comment.
     */
    static int directoryOf(byte[] zip) {
        return buffer(zip).getInt(zip.length - ZipFile.ENDHDR + ZipFile.ENDOFF);
    }

    /**
     * Puts a ZIP64 end record and its locator in front of the end record.
     */
    static byte[] addZip64EndRecord(byte[] zip, long count, long size, long offset) {
        int end = zip.length - ZipFile.ENDHDR;
        ByteBuffer buf = buffer(new byte[zip.length + 56 + 20]);
        buf.put(zip, 0, end);
        // the record: signature, size of the rest, versions, disks, entries on this disk and in total, directory
        buf.putInt(0x06064b50).putLong(44).putShort((short) 45).putShort((short) 45).putInt(0).putInt(0);
        buf.putLong(count).putLong(count).putLong(size).putLong(offset);
        // the locator: signature, disk, position of the record, number of disks
        buf.putInt(0x07064b50).putInt(0).putLong(end).putInt(1);
        buf.put(zip, end, ZipFile.ENDHDR);
        return buf.array();
    }

    /**
     * Opens an archive and reads its entry.
     */
    static void checkReadable(byte[] zip) throws IOException {
        File file = File.createTempFile("ZipFileEndRecordTests", ".zip");
        try {
            Files.write(file.toPath(), zip);
            try (ZipFile opened = new ZipFile(file)) {
                if (opened.size() != 1)
                    throw new AssertionError("expected one entry, but got " + opened.size());
                byte[] data = new byte[DATA.length + 1];
                int count = 0;
                try (InputStream in = opened.getInputStream(opened.getEntry("entry"))) {
                    for (int n; (n = in.read(data, count, data.length - count)) > 0; )
                        count += n;
                }
                if (!Arrays.equals(DATA, Arrays.copyOf(data, count)))
                    throw new AssertionError("read " + count + " wrong bytes");
            }
        } finally {
            file.delete();
        }
    }

    static void checkRejected(byte[] zip) throws IOException {
        try {
            checkReadable(zip);
        } catch (ZipException expected) {
            return;
        }
        throw new AssertionError("the archive was opened");
    }

    /**
     * Info-ZIP also writes a ZIP64 end record if it doesn't know the size of an entry in advance, as in
     * <code>echo hello | zip archive.zip -</code>. All values are in the usual end record as well then.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canOpenArchiveWithNeedlessZip64Record() throws Throwable {
        byte[] zip = createZip(null);
        int directory = directoryOf(zip);
        checkReadable(addZip64EndRecord(zip, 1, zip.length - ZipFile.ENDHDR - directory, directory));
    }

    /**
     * Here the usual end record says that the values are in the other one.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canOpenArchiveWithNeededZip64Record() throws Throwable {
        byte[] zip = createZip(null);
        int directory = directoryOf(zip);
        byte[] zip64 = addZip64EndRecord(zip, 1, zip.length - ZipFile.ENDHDR - directory, directory);
        int end = zip64.length - ZipFile.ENDHDR;
        buffer(zip64).putShort(end + ZipFile.ENDTOT, (short) -1).putInt(end + ZipFile.ENDSIZ, -1).putInt(end + ZipFile.ENDOFF, -1);
        checkReadable(zip64);
    }

    /**
     * A ZIP64 record can't have more entries than fit into the central directory.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldRejectZip64RecordWithTooManyEntries() throws Throwable {
        byte[] zip = createZip(null);
        int directory = directoryOf(zip);
        byte[] zip64 = addZip64EndRecord(zip, 1000, zip.length - ZipFile.ENDHDR - directory, directory);
        buffer(zip64).putShort(zip64.length - ZipFile.ENDHDR + ZipFile.ENDTOT, (short) -1);
        checkRejected(zip64);
    }

    /**
     * The comment of the archive contains the signature of an end record, with numbers behind it that make no sense.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canOpenArchiveWithSignatureInComment() throws Throwable {
        checkReadable(createZip("PK\005\006 is how the end record of an archive starts"));
    }

    /**
     * The same with enough text to be read in several pieces, and with nothing but signatures.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canOpenArchiveWithLongestComment() throws Throwable {
        StringBuilder comment = new StringBuilder();
        while (comment.length() + 4 <= 0xFFFF)
            comment.append("PK\005\006");
        while (comment.length() < 0xFFFF)
            comment.append(' ');
        checkReadable(createZip(comment.toString()));
    }

    /**
     * The length of the comment is wrong if something was appended to an archive. It can be opened all the same.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canOpenArchiveWithBytesBehindIt() throws Throwable {
        byte[] zip = createZip(null);
        checkReadable(Arrays.copyOf(zip, zip.length + 10));
        checkReadable(Arrays.copyOf(zip, zip.length + 10000));
    }

    /**
     * Turns the extra field of the entry into a ZIP64 field with the given length, and lets the directory say that the
     * sizes and the offset are in there.
     */
    static byte[] createZipWithZip64Field(int length) throws IOException {
        byte[] zip = createZip(null);
        int directory = directoryOf(zip);
        ByteBuffer buf = buffer(zip);
        int size = buf.getInt(directory + ZipFile.CENLEN);
        int compressedSize = buf.getInt(directory + ZipFile.CENSIZ);
        buf.putInt(directory + ZipFile.CENLEN, -1).putInt(directory + ZipFile.CENSIZ, -1).putInt(directory + ZipFile.CENOFF, -1);
        int field = directory + ZipFile.CENHDR + "entry".length();
        buf.putShort(field, (short) 1).putShort(field + 2, (short) length);
        buf.putLong(field + 4, size).putLong(field + 12, compressedSize).putLong(field + 20, 0);
        return zip;
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canReadEntryWithZip64Field() throws Throwable {
        checkReadable(createZipWithZip64Field(24));
    }

    /**
     * An entry whose ZIP64 field is damaged can't be read, but the archive can still be opened for the other ones. The
     * field is too short for its values here.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canOpenArchiveWithDamagedZip64Field() throws Throwable {
        for (int length = 0; length < 24; length += 4) {
            byte[] zip = createZipWithZip64Field(length);
            // the field also has to end where the extra data end
            int directory = directoryOf(zip);
            int cut = 24 - length;
            byte[] shorter = new byte[zip.length - cut];
            int fieldEnd = directory + ZipFile.CENHDR + "entry".length() + 4 + length;
            System.arraycopy(zip, 0, shorter, 0, fieldEnd);
            System.arraycopy(zip, fieldEnd + cut, shorter, fieldEnd, zip.length - fieldEnd - cut);
            ByteBuffer buf = buffer(shorter);
            buf.putShort(directory + ZipFile.CENEXT, (short) (4 + length));
            int end = shorter.length - ZipFile.ENDHDR;
            buf.putInt(end + ZipFile.ENDSIZ, end - directory);
            File file = File.createTempFile("ZipFileEndRecordTests", ".zip");
            try {
                Files.write(file.toPath(), shorter);
                try (ZipFile opened = new ZipFile(file)) {
                    long size = opened.getEntry("entry").getSize();
                    long expected = length < 8 ? 0xFFFFFFFFL : DATA.length;
                    if (size != expected)
                        throw new AssertionError("expected " + expected + " as the size with a field of " + length + " bytes, but got " + size);
                }
            } finally {
                file.delete();
            }
        }
    }

}
