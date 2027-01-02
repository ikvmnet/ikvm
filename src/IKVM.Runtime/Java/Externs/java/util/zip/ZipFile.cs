using System;
using System.IO;

using IKVM.Runtime;
using IKVM.Runtime.Accessors.Java.Io;

using Microsoft.Win32.SafeHandles;

namespace IKVM.Java.Externs.java.util.zip;

/// <summary>
/// Implements the native methods for 'java.util.zip.ZipFile'.
/// </summary>
static class ZipFile
{

#if FIRST_PASS == false

    /// <summary>
    /// Holds the value of <see cref="FileDescriptorAccessor"/>.
    /// </summary>
    static FileDescriptorAccessor fileDescriptorAccessor;

    /// <summary>
    /// Gives access to the private fields of 'java.io.FileDescriptor'.
    /// </summary>
    static FileDescriptorAccessor FileDescriptorAccessor => JVM.Internal.BaseAccessors.Get(ref fileDescriptorAccessor);

#endif

    /// <summary>
    /// Implements the native method 'deleteOnClose'.
    /// </summary>
    /// <param name="fd">The descriptor of the file, which has to be open for reading.</param>
    /// <param name="path">The path of the file.</param>
    /// <returns>
    /// <c>false</c> if that isn't possible, because the file is in the VFS or something else has it open. The descriptor may
    /// be closed then.
    /// </returns>
    public static bool deleteOnClose(object fd, string path)
    {
#if FIRST_PASS
        throw new NotImplementedException();
#else
        if (JVM.Vfs.IsPath(path))
            return false;

        try
        {
            // elsewhere, only the name of an open file goes at once, and its contents when it is closed
            if (RuntimeUtil.IsWindows == false)
            {
                File.Delete(path);
                return true;
            }

            // Windows deletes a file on close if it was opened that way. It refuses to do that while there is another handle
            // which doesn't let anybody delete the file, like the one of RandomAccessFile. So close that one first.
            new SafeFileHandle((IntPtr)FileDescriptorAccessor.GetPtr(fd), true).Dispose();
            FileDescriptorAccessor.SetPtr(fd, -1);
            FileDescriptorAccessor.SetStream(fd, new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1, FileOptions.DeleteOnClose));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return false;
        }
#endif
    }

}
