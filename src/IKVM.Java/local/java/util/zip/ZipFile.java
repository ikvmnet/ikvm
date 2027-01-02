/* ZipFile.java --
   Copyright (C) 2001, 2014
   Free Software Foundation, Inc.

This file is part of GNU Classpath.

GNU Classpath is free software; you can redistribute it and/or modify
it under the terms of the GNU General Public License as published by
the Free Software Foundation; either version 2, or (at your option)
any later version.

GNU Classpath is distributed in the hope that it will be useful, but
WITHOUT ANY WARRANTY; without even the implied warranty of
MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the GNU
General Public License for more details.

You should have received a copy of the GNU General Public License
along with GNU Classpath; see the file COPYING.  If not, write to the
Free Software Foundation, Inc., 51 Franklin Street, Fifth Floor, Boston, MA
02110-1301 USA.

Linking this library statically or dynamically with other modules is
making a combined work based on this library.  Thus, the terms and
conditions of the GNU General Public License cover the whole
combination.

As a special exception, the copyright holders of this library give you
permission to link this library with independent modules to produce an
executable, regardless of the license terms of these independent
modules, and to copy and distribute the resulting executable under
terms of your choice, provided that you also meet, for each linked
independent module, the terms and conditions of the license of that
module.  An independent module is a module which is not derived from
or based on this library.  If you modify this library, you may extend
this exception to your version of the library, but you are not
obligated to do so.  If you do not wish to do so, delete this
exception statement from your version. */


package java.util.zip;

import java.io.Closeable;
import java.io.EOFException;
import java.io.File;
import java.io.FileDescriptor;
import java.io.IOException;
import java.io.InputStream;
import java.io.RandomAccessFile;
import java.io.UnsupportedEncodingException;
import java.nio.charset.Charset;
import java.nio.charset.StandardCharsets;
import java.util.Enumeration;
import java.util.Iterator;
import java.util.LinkedHashMap;
import java.util.Spliterator;
import java.util.Spliterators;
import java.util.jar.JarFile;
import java.util.stream.Stream;
import java.util.stream.StreamSupport;
import static java.util.zip.ZipConstants64.*;

/**
 * This class represents a Zip archive.  You can ask for the contained
 * entries, or get an input stream for a file entry.  The entry is
 * automatically decompressed.
 *
 * This class is thread safe:  You can open input streams for arbitrary
 * entries in different threads.
 *
 * @author Jochen Hoenicke
 * @author Artur Biesiadowski
 */
public class ZipFile implements ZipConstants, Closeable
{

  /**
   * Mode flag to open a zip file for reading.
   */
  public static final int OPEN_READ = 0x1;

  /**
   * Mode flag to delete a zip file after reading.
   */
  public static final int OPEN_DELETE = 0x4;

  /**
   * This field isn't defined in the JDK's ZipConstants, but should be.
   */
  static final int ENDNRD =  4;

  // The most that is read from the file at once.
  private static final int MAX_READ = 65536;

  // Name of this zip file.
  private final String name;

  // Encoding to use for name and comment strings
  private final Charset charset;

  // File from which zip entries are read.
  private final RandomAccessFile raf;

  // Length of the file when it was opened. RandomAccessFile.length() finds the end by
  // seeking to it and back, which moves the file pointer that fillBuffer uses under the
  // raf lock, so it is called only here, before any stream exists.
  private final long rafLength;

  // The entries of this zip file when initialized and not yet closed.
  private LinkedHashMap<String, ZipEntry> entries;

  private boolean closed = false;
  private int manifestNum = 0;       // number of META-INF/MANIFEST.MF, case insensitive
  final boolean hasLocHeader;

  /**
   * Opens a Zip file with the given name for reading.
   * @exception IOException if a i/o error occured.
   * @exception ZipException if the file doesn't contain a valid zip
   * archive.  
   */
  public ZipFile(String name) throws ZipException, IOException
  {
    this(new File(name), OPEN_READ);
  }

  /**
   * Opens a Zip file reading the given File.
   * @exception IOException if a i/o error occured.
   * @exception ZipException if the file doesn't contain a valid zip
   * archive.  
   */
  public ZipFile(File file) throws ZipException, IOException
  {
    this(file, OPEN_READ);
  }

  /**
   * Opens a Zip file reading the given File.
   * @exception IOException if a i/o error occured.
   * @exception ZipException if the file doesn't contain a valid zip
   * archive.  
   */
  public ZipFile(File file, Charset charset) throws IOException
  {
    this(file, OPEN_READ, charset);
  }

  /**
   * Opens a Zip file reading the given File.
   * @exception IOException if a i/o error occured.
   * @exception ZipException if the file doesn't contain a valid zip
   * archive.  
   */
  public ZipFile(String name, Charset charset) throws IOException
  {
    this(new File(name), OPEN_READ, charset);
  }

  /**
   * Opens a Zip file reading the given File in the given mode.
   *
   * If the OPEN_DELETE mode is specified, the zip file will be deleted at
   * some time moment after it is opened. It will be deleted before the zip
   * file is closed or the Virtual Machine exits.
   * 
   * The contents of the zip file will be accessible until it is closed.
   *
   * @since JDK1.3
   * @param mode Must be one of OPEN_READ or OPEN_READ | OPEN_DELETE
   *
   * @exception IOException if a i/o error occured.
   * @exception ZipException if the file doesn't contain a valid zip
   * archive.  
   */
  public ZipFile(File file, int mode) throws IOException
  {
    this(file, mode, StandardCharsets.UTF_8);
  }

  /**
   * Opens a Zip file reading the given File in the given mode.
   *
   * If the OPEN_DELETE mode is specified, the zip file will be deleted at
   * some time moment after it is opened. It will be deleted before the zip
   * file is closed or the Virtual Machine exits.
   * 
   * The contents of the zip file will be accessible until it is closed.
   *
   * @since JDK1.7
   * @param mode Must be one of OPEN_READ or OPEN_READ | OPEN_DELETE
   * @param charset Character encoding to use for names and comments
   *
   * @exception IOException if a i/o error occured.
   * @exception ZipException if the file doesn't contain a valid zip
   * archive.  
   */
  public ZipFile(File file, int mode, Charset charset) throws IOException
  {
    if (mode != OPEN_READ && mode != (OPEN_READ | OPEN_DELETE))
      throw new IllegalArgumentException("Illegal mode: 0x" + Integer.toHexString(mode));
    if (charset == null)
      throw new NullPointerException("charset is null");
    if ((mode & OPEN_DELETE) != 0)
      {
        SecurityManager sm = System.getSecurityManager();
        if (sm != null)
          sm.checkDelete(file.getPath());
      }
    RandomAccessFile raf = new RandomAccessFile(file, "r");
    if ((mode & OPEN_DELETE) != 0 && !deleteOnClose(raf.getFD(), file.getPath()))
      {
        raf.close();
        raf = new RandomAccessFile(file, "r");
        file.deleteOnExit();
      }
    this.raf = raf;
    this.rafLength = raf.length();
    this.name = file.getPath();
    this.charset = charset;
    this.hasLocHeader = rafLength >= 4 && raf.readInt() == (int)((LOCSIG << 24) | ((LOCSIG & 0xFF00) << 8) | ((LOCSIG & 0xFF0000) >> 8) | (LOCSIG >> 24));

    boolean valid = false;

    try 
    {
        readEntries();
        ClassStubZipEntry.expandIkvmClasses(this, entries);
        valid = true;
    }
    catch (EOFException e)
    {
        throw new ZipException("invalid CEN header (bad header size)");
    } 
    finally
    {
        if (!valid)
        {
            try
            {
                raf.close();
            }
            catch (IOException e)
            {
                
            }
        }
      }
  }

  /**
   * Has an open file deleted when it is closed, or when the process ends. Its contents can be read until then. If this
   * returns false, that isn't possible, and the file has to be opened again.
   */
  private static native boolean deleteOnClose(FileDescriptor fd, String path);

  /**
   * Checks if file is closed and throws an exception.
   */
  private void checkClosed()
  {
    if (closed)
      throw new IllegalStateException("zip file closed");
  }

  /**
   * Read the central directory of a zip file and fill the entries
   * array.  This is called once, from the constructor.
   *
   * @exception IOException if a i/o error occured.
   * @exception ZipException if the central directory is malformed 
   */
  private void readEntries() throws IOException
  {
    PartialInputStream inp = new PartialInputStream(4096);
    long pos = inp.seekEndOfCentralDirectory();
    inp.skip(6);
    int count = inp.readLeUnsignedShort();
    long centralSize = inp.readLeUnsignedInt();    
    long centralOffset = inp.readLeUnsignedInt();

    // There can be a ZIP64 record even if all values fit into this one. Info-ZIP writes such archives.
    long zip64end = inp.seekZip64EndOfCentralDirectory(pos);
    if (zip64end != -1)
      {
        inp.skip(ZIP64_ENDTOT - 4);
        long count64 = inp.readLeLong();
        long centralSize64 = inp.readLeLong();
        long centralOffset64 = inp.readLeLong();
        if ((centralSize64 == centralSize || centralSize == ZIP64_MAGICVAL)
            && (centralOffset64 == centralOffset || centralOffset == ZIP64_MAGICVAL)
            && (count64 == count || count == ZIP64_MAGICCOUNT))
          {
            if (centralSize64 < 0 || centralOffset64 < 0)
              throw new ZipException("Zip64 END values exceed supported size");
            if (count64 < 0 || count64 > Integer.MAX_VALUE || count64 > centralSize64 / CENHDR)
              throw new ZipException("invalid END header (total entries count too large)");
            count = (int) count64;
            centralSize = centralSize64;
            centralOffset = centralOffset64;
            pos = zip64end;
          }
      }

    if (centralSize > pos)
      throw new ZipException("invalid END header (bad central directory size)");

    if (centralOffset > pos - centralSize)
      throw new ZipException("invalid END header (bad central directory offset)");

    if (centralSize + ENDHDR >= Integer.MAX_VALUE)
      throw new ZipException("invalid END header (central directory size too large)");

    // The offsets in the central directory count from the start of the zip data. That isn't the
    // start of the file if something was put in front of it, such as a script that runs the jar.
    long start = pos - centralSize - centralOffset;

    entries = new LinkedHashMap<String, ZipEntry> (count+count/2);
    inp.seek(pos - centralSize);
    
    while (inp.position() <= pos - CENHDR)
      {
        if (inp.readLeInt() != CENSIG)
          throw new ZipException("invalid CEN header (bad signature)");

        inp.skip(4);
        int flags = inp.readLeUnsignedShort();
        if ((flags & 1) != 0)
          throw new ZipException("invalid CEN header (encrypted entry)");
        int method = inp.readLeUnsignedShort();
        if (method != ZipEntry.STORED && method != ZipEntry.DEFLATED)
          throw new ZipException("invalid CEN header (bad compression method)");
        ZipEntry entry = new ZipEntry();
        entry.flag = flags;
        entry.method = method;
        entry.xdostime = inp.readLeUnsignedInt();
        entry.crc = inp.readLeUnsignedInt();
        entry.csize = inp.readLeUnsignedInt();
        entry.size = inp.readLeUnsignedInt();
        int nameLen = inp.readLeUnsignedShort();
        int extraLen = inp.readLeUnsignedShort();
        int commentLen = inp.readLeUnsignedShort();
        inp.skip(8);
        entry.offset = inp.readLeUnsignedInt();
        entry.name = inp.readString(nameLen, (flags & EFS) != 0);

        if (extraLen > 0)
          {
            byte[] extra = new byte[extraLen];
            inp.readFully(extra);
            entry.setExtra0(extra, false);
            readZip64ExtraField(entry, extra);
          }
        entry.offset += start;
        if (commentLen > 0)
          {
            entry.comment = inp.readString(commentLen, (flags & EFS) != 0);
          }
        if (isManifestName(entry.name))
          {
            manifestNum++;
          }
        entries.put(entry.name, entry);
      }

    if (inp.position() != pos)
      throw new ZipException("invalid CEN header (bad header size)");
  }

  private static void readZip64ExtraField(ZipEntry entry, byte[] extra)
  {
    if (entry.csize == ZIP64_MAGICVAL || entry.size == ZIP64_MAGICVAL
        || entry.offset == ZIP64_MAGICVAL)
      {
        for (int pos = 0; pos < extra.length - 4; )
          {
            int headerID = decodeLeUnsignedShort(extra, pos);
            int dataSize = decodeLeUnsignedShort(extra, pos + 2);
            pos += 4;
            if (headerID == ZIP64_EXTID)
              {
                // if the field is too short for a value, the rest of it is skipped
                if (entry.size == ZIP64_MAGICVAL)
                  {
                    if (dataSize < 8 || pos + 8 > extra.length)
                      break;
                    entry.size = decodeLeLong(extra, pos);
                    dataSize -= 8;
                    pos += 8;
                  }
                if (entry.csize == ZIP64_MAGICVAL)
                  {
                    if (dataSize < 8 || pos + 8 > extra.length)
                      break;
                    entry.csize = decodeLeLong(extra, pos);
                    dataSize -= 8;
                    pos += 8;
                  }
                if (entry.offset == ZIP64_MAGICVAL)
                  {
                    if (dataSize < 8 || pos + 8 > extra.length)
                      break;
                    entry.offset = decodeLeLong(extra, pos);
                  }
                break;
              }
            pos += dataSize;
          }
      }
  }

  private static int decodeLeUnsignedShort(byte[] b, int off)
  {
    return (b[off] & 0xFF) | ((b[off + 1] & 0xFF) << 8);
  }

  private static long decodeLeLong(byte[] b, int off)
  {
    return 0
        | ((b[off + 0] & 0xFFL) << 0)
        | ((b[off + 1] & 0xFFL) << 8)
        | ((b[off + 2] & 0xFFL) << 16)
        | ((b[off + 3] & 0xFFL) << 24)
        | ((b[off + 4] & 0xFFL) << 32)
        | ((b[off + 5] & 0xFFL) << 40)
        | ((b[off + 6] & 0xFFL) << 48)
        | ((b[off + 7] & 0xFFL) << 56);
  }

  /**
   * Closes the ZipFile.  This also closes all input streams given by
   * this class.  After this is called, no further method should be
   * called.
   * 
   * @exception IOException if a i/o error occured.
   */
  public void close() throws IOException
  {
    RandomAccessFile raf = this.raf;
    if (raf == null)
      return;

    synchronized (raf)
      {
        closed = true;
        entries = null;
        raf.close();
      }
  }

  /**
   * Calls the <code>close()</code> method when this ZipFile has not yet
   * been explicitly closed.
   */
  protected void finalize() throws IOException
  {
    if (!closed && raf != null) close();
  }

  /**
   * Returns an enumeration of all Zip entries in this Zip file.
   *
   * @exception IllegalStateException when the ZipFile has already been closed
   */
  public Enumeration<? extends ZipEntry> entries()
  {
    checkClosed();
    return new ZipEntryIterator(entries.values().iterator());
  }

  /**
   * Returns an ordered stream of all Zip entries in this Zip file.
   *
   * @exception IllegalStateException when the ZipFile has already been closed
   */
  public Stream<? extends ZipEntry> stream()
  {
    checkClosed();
    return StreamSupport.stream(Spliterators.spliterator(
            new ZipEntryIterator(entries.values().iterator()), size(),
            Spliterator.ORDERED | Spliterator.DISTINCT |
                    Spliterator.IMMUTABLE | Spliterator.NONNULL), false);
  }

  /**
   * Searches for a zip entry in this archive with the given name.
   *
   * @param name the name. May contain directory components separated by
   * slashes ('/').
   * @return the zip entry, or null if no entry with that name exists.
   *
   * @exception IllegalStateException when the ZipFile has already been closed
   */
  public ZipEntry getEntry(String name)
  {
    checkClosed();
    ZipEntry entry = entries.get(name);
    // If we didn't find it, maybe it's a directory.
    if (entry == null && !name.endsWith("/"))
      entry = entries.get(name + '/');
    return entry != null ? (ZipEntry)entry.clone() : null;
  }

  /**
   * Creates an input stream reading the given zip entry as
   * uncompressed data.  Normally zip entry should be an entry
   * returned by getEntry() or entries().
   *
   * This implementation returns null if the requested entry does not
   * exist.  This decision is not obviously correct, however, it does
   * appear to mirror Sun's implementation, and it is consistant with
   * their javadoc.  On the other hand, the old JCL book, 2nd Edition,
   * claims that this should return a "non-null ZIP entry".  We have
   * chosen for now ignore the old book, as modern versions of Ant (an
   * important application) depend on this behaviour.  See discussion
   * in this thread:
   * http://gcc.gnu.org/ml/java-patches/2004-q2/msg00602.html
   *
   * @param entry the entry to create an InputStream for.
   * @return the input stream, or null if the requested entry does not exist.
   *
   * @exception IllegalStateException when the ZipFile has already been closed
   * @exception IOException if a i/o error occured.
   * @exception ZipException if the Zip archive is malformed.  
   */
  public InputStream getInputStream(ZipEntry entry) throws IOException
  {
    checkClosed();

    final ZipEntry zipEntry = entries.get(entry.getName());
    if (zipEntry == null)
      return null;

    if (zipEntry instanceof ClassStubZipEntry)
      return ((ClassStubZipEntry)zipEntry).getInputStream();

    PartialInputStream inp = new PartialInputStream(1024) {
        void lazyInitialSeek() throws IOException {
            seek(zipEntry.offset);

            if (readLeInt() != LOCSIG)
              throw new ZipException("invalid LOC header (bad signature)");

            skip(22);

            int nameLen = readLeUnsignedShort();
            int extraLen = readLeUnsignedShort();
            skip(nameLen + extraLen);

            setLength(zipEntry.getCompressedSize());
        }
    };

    switch (zipEntry.getMethod())
      {
      case ZipOutputStream.STORED:
        return inp;
      case ZipOutputStream.DEFLATED:
        // MORE: Compute good size for inflater stream:
        long size = zipEntry.getSize() + 2; // Inflater likes a bit of slack
        if (size > 65536) size = 8192;
        if (size <= 0) size = 4096;
        return new ZipFileInflaterInputStream(inp, new Inflater(true), (int)size, zipEntry.getSize());
      default:
        throw new ZipException("invalid compression method");
      }
  }
  
  /**
   * Returns the (path) name of this zip file.
   */
  public String getName()
  {
    return name;
  }

  /**
   * Returns the number of entries in this zip file.
   *
   * @exception IllegalStateException when the ZipFile has already been closed
   */
  public int size()
  {
    checkClosed();
    return entries.size();
  }

  /**
   * Returns the zip file comment.
   *
   * @exception IllegalStateException when the ZipFile has already been closed
   */
  public synchronized String getComment()
  {
    checkClosed();
    try
    {
        PartialInputStream inp = new PartialInputStream(4096);
        long pos = inp.seekEndOfCentralDirectory();
        inp.skip(16);
        int commentLength = inp.readLeUnsignedShort();
        if (commentLength == 0)
          return null;
        return inp.readString(commentLength, false);
    }
    catch (IOException e)
    {
        return null;
    }
  }

  private static class ZipEntryIterator implements Enumeration<ZipEntry>, Iterator<ZipEntry>
  {
    private final Iterator<ZipEntry> elements;

    public ZipEntryIterator(Iterator<ZipEntry> elements)
    {
      this.elements = elements;
    }

    public boolean hasMoreElements()
    {
      return hasNext();
    }

    public boolean hasNext()
    {
      return elements.hasNext();
    }

    public ZipEntry nextElement()
    {
      return next();
    }

    public ZipEntry next()
    {
      /* We return a clone, just to be safe that the user doesn't
       * change the entry.  
       */
      return (ZipEntry) (elements.next().clone());
    }
  }

  /**
   * The stream for a DEFLATED entry.
   */
  private static class ZipFileInflaterInputStream extends InflaterInputStream
  {
    private volatile boolean closeRequested = false;
    private boolean eof = false;
    private final long size;

    ZipFileInflaterInputStream(InputStream in, Inflater inf, int bufferSize, long size)
    {
      super(in, inf, bufferSize);
      this.size = size;
    }

    public void close() throws IOException
    {
      if (closeRequested)
        return;
      closeRequested = true;

      super.close();
      // Otherwise its memory stays until the garbage collector finds the inflater.
      inf.end();
    }

    // Override fill() method to provide an extra "dummy" byte
    // at the end of the input stream. This is required when
    // using the "nowrap" Inflater option.
    protected void fill() throws IOException
    {
      if (eof)
        throw new EOFException("Unexpected end of ZLIB input stream");
      len = in.read(buf, 0, buf.length);
      if (len == -1)
        {
          buf[0] = 0;
          len = 1;
          eof = true;
        }
      inf.setInput(buf, 0, len);
    }

    public int available() throws IOException
    {
      if (closeRequested)
        return 0;
      long avail = size - inf.getBytesWritten();
      return avail > Integer.MAX_VALUE ? Integer.MAX_VALUE : (int) avail;
    }
  }

  private class PartialInputStream extends InputStream
  {
    // getInputStream returns this stream itself for a STORED entry, and callers may read it
    // from several threads, as ZipEntryFreeTest and MultiThreadedReadTest do. So available,
    // read and skip hold this lock while they use the fields below. The other methods take no
    // lock. They are called from those three, or on streams that never escape (readEntries,
    // getComment). The InflaterInputStream returned for a DEFLATED entry is not safe to share
    // between threads, as in the JDK.
    //
    // The lock is private, rather than the stream's own monitor, because callers lock the
    // stream too. InputStreamReader passes the stream to Reader as its lock, and Reader.skip
    // holds that lock while it calls into the decoder, which then takes its own lock, the
    // InputStreamReader. A read on another thread takes the decoder's lock first and then
    // calls read or available here, so if these methods locked the stream, the two threads
    // could deadlock. The lock order is lock, then raf.
    private final Object lock = new Object();
    private final byte[] buffer;
    private long bufferOffset;
    private int pos;
    private long end;
    private boolean lazy;

    public PartialInputStream(int bufferSize)
      throws IOException
    {
      buffer = new byte[bufferSize];
      bufferOffset = -buffer.length;
      pos = buffer.length;
      end = rafLength;
      lazy = true;
    }

    // Seek to the "end of central directory record" and position
    // the stream after the ENDSIG and return the file offset
    // where the record starts.
    long seekEndOfCentralDirectory() throws IOException
    {
      /* Search for the End Of Central Directory.  When a zip comment is 
       * present the directory may start earlier.
       * Note that a comment has a maximum length of 64K, so that is the
       * maximum we search backwards.
       */
      long length = rafLength;
      if (length == 0)
        throw new ZipException("zip file is empty");
      long top = Math.max(0, length - ENDHDR - 0xFFFF);
      for (long pos = length - ENDHDR; pos >= top; pos--)
        {
          // fill the buffer with what comes before pos, instead of once for each step
          if (pos < bufferOffset)
            fillBuffer(Math.max(top, pos + 4 - buffer.length));
          seek(pos);
          if (readLeInt() == ENDSIG && isEndOfCentralDirectory(pos))
            {
              seek(pos + 4);
              return pos;
            }
        }
      throw new ZipException("error in opening zip file");
    }

    // Tells whether the record at pos is the real one. A comment can contain the same signature. The comment of the real
    // record goes up to the end of the file. If something was appended to the archive, that isn't so, but then there is a
    // central directory and an entry at the offsets that the record gives.
    private boolean isEndOfCentralDirectory(long pos) throws IOException
    {
      seek(pos + ENDSIZ);
      long centralPos = pos - readLeUnsignedInt();
      long firstPos = centralPos - readLeUnsignedInt();
      if (pos + ENDHDR + readLeUnsignedShort() == rafLength)
        return true;
      if (firstPos < 0)
        return false;
      seek(centralPos);
      if (readLeInt() != CENSIG)
        return false;
      seek(firstPos);
      return readLeInt() == LOCSIG;
    }

    // Seek to the "ZIP64 end of central directory record" and position the stream after its signature. The record is found
    // with a locator in front of the "end of central directory record" at endpos. Returns the file offset of the record, or
    // -1 if there is none.
    long seekZip64EndOfCentralDirectory(long endpos) throws IOException
    {
      if (endpos < ZIP64_LOCHDR)
        return -1;
      seek(endpos - ZIP64_LOCHDR);
      if (readLeInt() != ZIP64_LOCSIG)
        return -1;
      skip(4);
      long pos = readLeLong();
      if (pos < 0 || pos > rafLength - ZIP64_ENDHDR)
        return -1;
      seek(pos);
      return readLeInt() == ZIP64_ENDSIG ? pos : -1;
    }

    void lazyInitialSeek() throws IOException
    {
    }

    // Runs lazyInitialSeek the first time the stream is used. lazy is cleared first, because
    // lazyInitialSeek reads through this stream. If the seek fails, the stream is put back as
    // it was, so that the next call tries again rather than reading on from where it stopped.
    private void initialSeek() throws IOException
    {
      lazy = false;
      boolean done = false;
      try
        {
          lazyInitialSeek();
          done = true;
        }
      finally
        {
          if (!done)
            {
              lazy = true;
              bufferOffset = -buffer.length;
              pos = buffer.length;
              end = rafLength;
            }
        }
    }

    void setLength(long length)
    {
      end = bufferOffset + pos + length;
    }

    // Moves the buffer to offset and fills it. Until the fill succeeds, the buffer is empty at
    // offset, so if the fill fails, the next read tries again rather than returning what the
    // buffer held before.
    private void fillBuffer(long offset) throws IOException
    {
      bufferOffset = offset - buffer.length;
      pos = buffer.length;
      readFile(offset, buffer, 0, (int) Math.min(buffer.length, end - offset));
      bufferOffset = offset;
      pos = 0;
    }

    private void readFile(long offset, byte[] b, int off, int len) throws IOException
    {
      synchronized (raf)
        {
          // close() sets closed and closes raf while it holds this lock.
          if (closed)
            throw new ZipException("ZipFile closed");

          raf.seek(offset);
          raf.readFully(b, off, len);
        }
    }

    public int available() throws IOException
    {
      synchronized (lock)
        {
          if (lazy)
            initialSeek();
          long amount = end - (bufferOffset + pos);
          if (amount > Integer.MAX_VALUE)
            return Integer.MAX_VALUE;
          return (int) amount;
        }
    }
    
    public int read() throws IOException
    {
      synchronized (lock)
        {
          if (bufferOffset + pos >= end)
            return -1;
          if (pos == buffer.length)
            {
              if (lazy)
                {
                  initialSeek();
                  return read();
                }
              fillBuffer(bufferOffset + buffer.length);
            }

          return buffer[pos++] & 0xFF;
        }
    }

    public int read(byte[] b, int off, int len) throws IOException
    {
      synchronized (lock)
        {
          if (lazy)
            initialSeek();

          if (len > end - (bufferOffset + pos))
            {
              len = (int) (end - (bufferOffset + pos));
              if (len == 0)
                return -1;
            }

          int totalBytesRead = Math.min(buffer.length - pos, len);
          System.arraycopy(buffer, pos, b, off, totalBytesRead);
          pos += totalBytesRead;
          off += totalBytesRead;
          len -= totalBytesRead;

          // Now the buffer is used up. As much as doesn't fit into it goes straight into the caller's array, but not
          // all at once, because RandomAccessFile needs as much native memory for it.
          while (len >= buffer.length)
            {
              int count = Math.min(len, MAX_READ);
              readFile(bufferOffset + buffer.length, b, off, count);
              bufferOffset += count;
              off += count;
              len -= count;
              totalBytesRead += count;
            }

          if (len > 0)
            {
              fillBuffer(bufferOffset + buffer.length);
              System.arraycopy(buffer, pos, b, off, len);
              pos += len;
              totalBytesRead += len;
            }

          return totalBytesRead;
        }
    }

    public long skip(long amount) throws IOException
    {
      synchronized (lock)
        {
          if (lazy)
            initialSeek();
          if (amount < 0)
            return 0;
          if (amount > end - (bufferOffset + pos))
            amount = end - (bufferOffset + pos);
          seek(bufferOffset + pos + amount);
          return amount;
        }
    }

    void seek(long newpos) throws IOException
    {
      long offset = newpos - bufferOffset;
      if (offset >= 0 && offset <= buffer.length)
        {
          pos = (int) offset;
        }
      else
        {
          fillBuffer(newpos);
        }
    }

    long position()
    {
      return bufferOffset + pos;
    }

    void readFully(byte[] buf) throws IOException
    {
      if (read(buf, 0, buf.length) != buf.length)
        throw new EOFException();
    }

    void readFully(byte[] buf, int off, int len) throws IOException
    {
      if (read(buf, off, len) != len)
        throw new EOFException();
    }

    int readLeUnsignedShort() throws IOException
    {
      int result;
      if(pos + 1 < buffer.length)
        {
          result = ((buffer[pos + 0] & 0xff) | (buffer[pos + 1] & 0xff) << 8);
          pos += 2;
        }
      else
        {
          int b0 = read();
          int b1 = read();
          if (b1 == -1)
            throw new EOFException();
          result = (b0 & 0xff) | (b1 & 0xff) << 8;
        }
      return result;
    }

    int readLeInt() throws IOException
    {
      int result;
      if(pos + 3 < buffer.length)
        {
          result = (((buffer[pos + 0] & 0xff) | (buffer[pos + 1] & 0xff) << 8)
                   | ((buffer[pos + 2] & 0xff)
                       | (buffer[pos + 3] & 0xff) << 8) << 16);
          pos += 4;
        }
      else
        {
          int b0 = read();
          int b1 = read();
          int b2 = read();
          int b3 = read();
          if (b3 == -1)
            throw new EOFException();
          result =  (((b0 & 0xff) | (b1 & 0xff) << 8) | ((b2 & 0xff)
                    | (b3 & 0xff) << 8) << 16);
        }
      return result;
    }

    final long readLeUnsignedInt() throws IOException
    {
      return readLeInt() & 0xffffffffL;
    }
    
    final long readLeLong() throws IOException
    {
      return readLeUnsignedInt() | (readLeUnsignedInt() << 32);
    }

    /**
     * Decode chars from byte buffer using charset encoding.  This
     * operation is performance-critical since a jar file contains a
     * large number of strings for the name of each file in the
     * archive.  This routine therefore avoids using the expensive
     * utf8Decoder when decoding is straightforward.
     *
     * @param buffer the buffer that contains the encoded character
     *        data
     * @param pos the index in buffer of the first byte of the encoded
     *        data
     * @param length the length of the encoded data in number of
     *        bytes.
     *
     * @return a String that contains the decoded characters.
     */
    private String decodeChars(byte[] buffer, int pos, int length, boolean utf8)
      throws IOException
    {
      if (!utf8 && charset != StandardCharsets.UTF_8)
        return new String(buffer, pos, length, charset);

      for (int i = pos; i < pos + length; i++)
        {
          if (buffer[i] <= 0)
            return new String(buffer, pos, length, "UTF-8");
        }
      return new String(buffer, 0, pos, length);
    }

    String readString(int length, boolean utf8) throws IOException
    {
      if (length > end - (bufferOffset + pos))
        throw new EOFException();

      String result = null;
      try
        {
          if (buffer.length - pos >= length)
            {
              result = decodeChars(buffer, pos, length, utf8);
              pos += length;
            }
          else
            {
              byte[] b = new byte[length];
              readFully(b);
              result = decodeChars(b, 0, length, utf8);
            }
        }
      catch (UnsupportedEncodingException uee)
        {
          throw new AssertionError(uee);
        }
      return result;
    }
  }

  private int getManifestNum() {
    return manifestNum;
  }

  public static boolean isManifestName(String name)
  {
    return JarFile.MANIFEST_NAME.equalsIgnoreCase(name);
  }

  static {
    sun.misc.SharedSecrets.setJavaUtilZipFileAccess(
      new sun.misc.JavaUtilZipFileAccess() {
        public boolean startsWithLocHeader(ZipFile zip) {
          return zip.hasLocHeader;
        }
        public int getManifestNum(JarFile jar) {
          return ((ZipFile)jar).getManifestNum();
        }
      }
    );
  }
}