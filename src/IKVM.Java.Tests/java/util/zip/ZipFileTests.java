package ikvm.tests.java.java.util.zip;

import java.io.File;
import java.io.FileOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.InputStreamReader;
import java.io.RandomAccessFile;
import java.nio.ByteBuffer;
import java.nio.ByteOrder;
import java.nio.file.Files;
import java.util.Arrays;
import java.util.Random;
import java.util.concurrent.CountDownLatch;
import java.util.concurrent.atomic.AtomicBoolean;
import java.util.concurrent.atomic.AtomicLong;
import java.util.concurrent.atomic.AtomicLongArray;
import java.util.concurrent.atomic.AtomicReference;
import java.util.zip.CRC32;
import java.util.zip.ZipEntry;
import java.util.zip.ZipException;
import java.util.zip.ZipFile;
import java.util.zip.ZipOutputStream;

@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ZipFileTests {

    static final String COMMENT = "ZipFileTests";

    /**
     * Writes a zip file with one STORED entry per name, each holding the given data, and with
     * COMMENT as its comment.
     */
    static File createStoredZip(byte[] data, String... names) throws IOException {
        CRC32 crc = new CRC32();
        crc.update(data);
        File file = File.createTempFile("ZipFileTests", ".zip");
        try (ZipOutputStream zip = new ZipOutputStream(new FileOutputStream(file))) {
            zip.setMethod(ZipOutputStream.STORED);
            zip.setComment(COMMENT);
            for (String name : names) {
                ZipEntry entry = new ZipEntry(name);
                entry.setSize(data.length);
                entry.setCompressedSize(data.length);
                entry.setCrc(crc.getValue());
                zip.putNextEntry(entry);
                zip.write(data);
                zip.closeEntry();
            }
        } catch (Throwable t) {
            file.delete();
            throw t;
        }
        return file;
    }

    /**
     * Puts something in front of a zip file, without changing the offsets in it.
     */
    static void prepend(byte[] prefix, File file) throws IOException {
        byte[] zip = Files.readAllBytes(file.toPath());
        try (FileOutputStream out = new FileOutputStream(file)) {
            out.write(prefix);
            out.write(zip);
        }
    }

    /**
     * Checks that the entry holds exactly the given data.
     */
    static void assertEntry(byte[] data, ZipFile zip, String name) throws IOException {
        byte[] buf = new byte[data.length + 1];
        int count = 0;
        try (InputStream in = zip.getInputStream(zip.getEntry(name))) {
            for (int n; (n = in.read(buf, count, buf.length - count)) > 0; )
                count += n;
        }
        if (!Arrays.equals(data, Arrays.copyOf(buf, count)))
            throw new AssertionError("read the wrong " + count + " bytes for " + name);
    }

    /**
     * Starts the threads as daemons, so that a deadlocked one cannot keep the test host alive.
     */
    static void start(Thread... threads) {
        for (Thread thread : threads) {
            thread.setDaemon(true);
            thread.start();
        }
    }

    /**
     * Waits for the threads, failing if any is still running when the timeout expires.
     */
    static void join(long timeoutMillis, Thread... threads) throws InterruptedException {
        long deadline = System.currentTimeMillis() + timeoutMillis;
        for (Thread thread : threads) {
            thread.join(Math.max(1, deadline - System.currentTimeMillis()));
            if (thread.isAlive())
                throw new AssertionError(thread.getName() + " is still running after " + timeoutMillis + " ms");
        }
    }

    /**
     * Several threads read one entry stream at once, as ZipEntryFreeTest and MultiThreadedReadTest do.
     * Between them they must get every byte of the entry exactly once, and no read may throw.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canReadOneEntryStreamFromSeveralThreads() throws Throwable {
        byte[] data = new byte[4 * 1024 * 1024];
        new Random(1).nextBytes(data);
        long[] dataCounts = new long[256];
        for (byte b : data)
            dataCounts[b & 0xFF]++;
        File file = createStoredZip(data, "entry");
        try (ZipFile zip = new ZipFile(file)) {
            final InputStream in = zip.getInputStream(zip.getEntry("entry"));
            final CountDownLatch go = new CountDownLatch(1);
            final AtomicLong total = new AtomicLong();
            final AtomicLongArray counts = new AtomicLongArray(256);
            final AtomicReference<Throwable> failure = new AtomicReference<>();
            Thread[] readers = new Thread[8];
            for (int i = 0; i < readers.length; i++) {
                final boolean bulk = i % 2 == 1;
                readers[i] = new Thread(() -> {
                    try {
                        go.await();
                        long count = 0;
                        long[] mine = new long[256];
                        if (bulk) {
                            // not a multiple of the stream's 1024 byte buffer
                            byte[] buf = new byte[1000];
                            for (int n; (n = in.read(buf, 0, buf.length)) != -1; ) {
                                count += n;
                                for (int j = 0; j < n; j++)
                                    mine[buf[j] & 0xFF]++;
                            }
                        } else {
                            for (int b; (b = in.read()) != -1; ) {
                                count++;
                                mine[b]++;
                            }
                        }
                        total.addAndGet(count);
                        for (int v = 0; v < mine.length; v++)
                            counts.addAndGet(v, mine[v]);
                    } catch (Throwable t) {
                        failure.compareAndSet(null, t);
                    }
                }, "reader-" + i);
            }
            start(readers);
            go.countDown();
            join(60000, readers);
            if (failure.get() != null)
                throw new AssertionError("a reader failed", failure.get());
            if (total.get() != data.length)
                throw new AssertionError("the readers got " + total.get() + " bytes between them, but the entry holds " + data.length);
            // A byte handed out twice and another one never would leave the total right, but not how
            // often each value came up.
            for (int v = 0; v < dataCounts.length; v++)
                if (counts.get(v) != dataCounts[v])
                    throw new AssertionError("the readers got " + counts.get(v) + " bytes of value " + v + " between them, but the entry holds " + dataCounts[v]);
        } finally {
            file.delete();
        }
    }

    /**
     * Opening entry streams and reading the comment must not disturb a stream of the same ZipFile
     * that another thread is reading. getInputStream and getComment used to call
     * RandomAccessFile.length(), which seeks to the end of the file and back while other streams use
     * the file pointer. getComment also reads the end of the file itself, through the same pointer.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canOpenEntryStreamsWhileAnotherIsRead() throws Throwable {
        byte[] data = new byte[1024 * 1024];
        new Random(2).nextBytes(data);
        File file = createStoredZip(data, "a", "b");
        try (ZipFile zip = new ZipFile(file)) {
            final ZipEntry a = zip.getEntry("a");
            final ZipEntry b = zip.getEntry("b");
            final AtomicBoolean done = new AtomicBoolean();
            final AtomicReference<Throwable> failure = new AtomicReference<>();
            Thread[] openers = new Thread[2];
            for (int i = 0; i < openers.length; i++) {
                openers[i] = new Thread(() -> {
                    try {
                        while (!done.get()) {
                            zip.getInputStream(b).close();
                            String comment = zip.getComment();
                            if (!COMMENT.equals(comment))
                                throw new AssertionError("getComment returned " + comment);
                        }
                    } catch (Throwable t) {
                        failure.compareAndSet(null, t);
                    }
                }, "opener-" + i);
            }
            start(openers);
            try {
                byte[] buf = new byte[8192];
                for (int round = 0; round < 20; round++) {
                    try (InputStream in = zip.getInputStream(a)) {
                        int offset = 0;
                        for (int n; (n = in.read(buf, 0, buf.length)) != -1; ) {
                            if (offset + n > data.length)
                                throw new AssertionError("round " + round + " read more than the entry's " + data.length + " bytes");
                            for (int i = 0; i < n; i++)
                                if (buf[i] != data[offset + i])
                                    throw new AssertionError("round " + round + " read the wrong value for byte " + (offset + i));
                            offset += n;
                        }
                        if (offset != data.length)
                            throw new AssertionError("round " + round + " read " + offset + " of the entry's " + data.length + " bytes");
                    }
                }
            } finally {
                done.set(true);
                join(60000, openers);
            }
            if (failure.get() != null)
                throw new AssertionError("an opener failed", failure.get());
        } finally {
            file.delete();
        }
    }

    /**
     * Two threads share an InputStreamReader over an entry stream, one skipping and one reading.
     * InputStreamReader passes the stream to Reader as its lock, and Reader.skip holds that lock
     * while it calls into the decoder, which then takes its own lock, the InputStreamReader. The
     * reading thread takes the decoder's lock first, and the decoder calls the stream's read() and,
     * from ready(), its available() while it holds it. If the stream locked its own monitor in those
     * methods, the two threads would deadlock.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canShareReaderOverEntryStreamBetweenThreads() throws Throwable {
        byte[] data = new byte[1024 * 1024];
        for (int i = 0; i < data.length; i++)
            data[i] = (byte) ('a' + i % 26);
        File file = createStoredZip(data, "entry");
        try (ZipFile zip = new ZipFile(file)) {
            final InputStreamReader reader = new InputStreamReader(zip.getInputStream(zip.getEntry("entry")), "ISO-8859-1");
            final AtomicBoolean eof = new AtomicBoolean();
            final AtomicReference<Throwable> failure = new AtomicReference<>();
            Thread skipper = new Thread(() -> {
                try {
                    while (!eof.get())
                        if (reader.skip(1) == 0)
                            eof.set(true);
                } catch (Throwable t) {
                    failure.compareAndSet(null, t);
                    eof.set(true);
                }
            }, "skipper");
            Thread readerThread = new Thread(() -> {
                try {
                    while (!eof.get()) {
                        reader.ready();
                        if (reader.read() == -1)
                            eof.set(true);
                    }
                } catch (Throwable t) {
                    failure.compareAndSet(null, t);
                    eof.set(true);
                }
            }, "reader");
            start(skipper, readerThread);
            join(60000, skipper, readerThread);
            if (failure.get() != null)
                throw new AssertionError("a thread failed", failure.get());
        } finally {
            file.delete();
        }
    }

    /**
     * A read that fails must leave the stream where it was. Here the ZipFile is closed while the
     * stream still has bytes in its buffer. The stream may return those, but once a read fails, every
     * read after it must fail too, rather than return what the buffer held before. The JDK's stream
     * reports the end instead, which also passes.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldNotReturnStaleBytesAfterReadFails() throws Throwable {
        byte[] data = new byte[64 * 1024];
        new Random(3).nextBytes(data);
        File file = createStoredZip(data, "entry");
        try {
            InputStream in;
            try (ZipFile zip = new ZipFile(file)) {
                in = zip.getInputStream(zip.getEntry("entry"));
                for (int i = 0; i < 100; i++)
                    if (in.read() != (data[i] & 0xFF))
                        throw new AssertionError("read the wrong value for byte " + i);
            }
            // Whatever the stream still returns must be the entry's next bytes.
            int offset = 100;
            String stop;
            while (true) {
                int b;
                try {
                    b = in.read();
                } catch (IOException e) {
                    stop = "failing with " + e;
                    break;
                }
                if (b == -1) {
                    stop = "reporting the end";
                    break;
                }
                if (offset == data.length || b != (data[offset] & 0xFF))
                    throw new AssertionError("read the wrong value for byte " + offset + " after the ZipFile was closed");
                offset++;
            }
            byte[] buf = new byte[16];
            for (int i = 0; i < 3; i++) {
                int b;
                try {
                    b = in.read();
                } catch (IOException expected) {
                    b = -1;
                }
                if (b != -1)
                    throw new AssertionError("read() returned " + b + " after " + stop);
                int n;
                try {
                    n = in.read(buf, 0, buf.length);
                } catch (IOException expected) {
                    n = -1;
                }
                if (n != -1)
                    throw new AssertionError("read(byte[], int, int) returned " + n + " bytes after " + stop);
            }
        } finally {
            file.delete();
        }
    }

    /**
     * If the first read cannot seek to the entry's data, here because the entry's local header is
     * damaged, the stream must stay as it was, so that the next read fails the same way rather than
     * return the header and the bytes after it.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldNotReturnHeaderBytesAfterInitialSeekFails() throws Throwable {
        byte[] data = new byte[4096];
        new Random(4).nextBytes(data);
        File file = createStoredZip(data, "entry");
        try {
            // The entry's local header starts the file. ZipFile reads the central directory when it
            // opens the file, and that is left alone.
            try (RandomAccessFile raf = new RandomAccessFile(file, "rw")) {
                raf.write(0);
            }
            try (ZipFile zip = new ZipFile(file)) {
                InputStream in = zip.getInputStream(zip.getEntry("entry"));
                for (int i = 0; i < 3; i++) {
                    int b;
                    try {
                        b = in.read();
                    } catch (ZipException expected) {
                        continue;
                    }
                    throw new AssertionError("read() returned " + b + " from an entry whose local header is damaged");
                }
            }
        } finally {
            file.delete();
        }
    }

    /**
     * A jar can start with a script that runs it, or with a program. The offsets in its central
     * directory then don't count from the start of the file.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canReadEntriesOfFileWithPrefix() throws Throwable {
        byte[] data = new byte[5000];
        new Random(5).nextBytes(data);
        File file = createStoredZip(data, "a", "b");
        try {
            prepend("#!/bin/sh\nexec java -jar \"$0\" \"$@\"\n".getBytes("US-ASCII"), file);
            try (ZipFile zip = new ZipFile(file)) {
                assertEntry(data, zip, "a");
                assertEntry(data, zip, "b");
            }
        } finally {
            file.delete();
        }
    }

    /**
     * The same for an entry whose offset is in its ZIP64 extra field. ZipOutputStream writes that
     * only for files over 4 GB. So it writes an extra field with an unknown ID here, which the test
     * then turns into a ZIP64 field.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canReadEntryWithZip64OffsetOfFileWithPrefix() throws Throwable {
        byte[] data = new byte[5000];
        new Random(6).nextBytes(data);
        File file = File.createTempFile("ZipFileTests", ".zip");
        try {
            try (ZipOutputStream zip = new ZipOutputStream(new FileOutputStream(file))) {
                ZipEntry entry = new ZipEntry("entry");
                entry.setExtra(new byte[] { 0x55, 0x55, 8, 0, 0, 0, 0, 0, 0, 0, 0, 0 });
                zip.putNextEntry(entry);
                zip.write(data);
                zip.closeEntry();
            }
            byte[] bytes = Files.readAllBytes(file.toPath());
            ByteBuffer zipped = ByteBuffer.wrap(bytes).order(ByteOrder.LITTLE_ENDIAN);
            int directory = zipped.getInt(bytes.length - ZipFile.ENDHDR + ZipFile.ENDOFF);
            zipped.putInt(directory + ZipFile.CENOFF, -1);
            // The extra field follows the entry's name. The eight bytes in it are the offset, 0.
            zipped.putShort(directory + ZipFile.CENHDR + "entry".length(), (short) 1);
            Files.write(file.toPath(), bytes);
            prepend(new byte[100], file);
            try (ZipFile zip = new ZipFile(file)) {
                assertEntry(data, zip, "entry");
            }
        } finally {
            file.delete();
        }
    }

    /**
     * The offset of the central directory decides where the entries are, so one that can't be right has to be refused.
     * It is a signed number here, but not in the file.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void shouldRefuseZip64DirectoryOffsetThatIsTooLarge() throws Throwable {
        File file = createStoredZip(new byte[10], "entry");
        try {
            byte[] bytes = Files.readAllBytes(file.toPath());
            int end = bytes.length - ZipFile.ENDHDR - COMMENT.length();
            ByteBuffer zipped = ByteBuffer.allocate(bytes.length + 76).order(ByteOrder.LITTLE_ENDIAN);
            zipped.put(bytes, 0, end);
            // The ZIP64 END record and its locator, in front of the END record.
            ByteBuffer old = ByteBuffer.wrap(bytes).order(ByteOrder.LITTLE_ENDIAN);
            zipped.putInt(0x06064b50).putLong(44).putInt(0).putInt(0).putInt(0).putLong(1).putLong(1);
            zipped.putLong(old.getInt(end + ZipFile.ENDSIZ)).putLong(-1);
            zipped.putInt(0x07064b50).putInt(0).putLong(end).putInt(1);
            zipped.put(bytes, end, bytes.length - end);
            zipped.putInt(end + 76 + ZipFile.ENDOFF, -1);
            Files.write(file.toPath(), zipped.array());
            try (ZipFile zip = new ZipFile(file)) {
                throw new AssertionError("expected a ZipException");
            } catch (ZipException expected) {
            }
        } finally {
            file.delete();
        }
    }

}
