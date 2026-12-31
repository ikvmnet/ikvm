using System;
using System.Diagnostics;
using System.IO;
#if NETFRAMEWORK
using System.Linq;
#endif
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
#if NETFRAMEWORK
using System.Security;
using System.Security.Permissions;
#endif
using System.Threading;

using FluentAssertions;

using IKVM.Java.Tests.Util;
#if NETFRAMEWORK
using IKVM.Runtime;
#endif

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Tests what the classes of a class loader that can be unloaded can use of .NET.
    /// </summary>
    [TestClass]
    public class DotNetInteropTests
    {

        /// <summary>
        /// The Java compiler doesn't know the types of .NET, so it gets these. The class loader finds the real ones.
        /// </summary>
        static readonly InMemoryCodeUnit[] standIns = [
            new("cli.System.Runtime.InteropServices.DllImportAttribute", """
                package cli.System.Runtime.InteropServices;

                public class DllImportAttribute {

                    @java.lang.annotation.Retention(java.lang.annotation.RetentionPolicy.RUNTIME)
                    public @interface Annotation {
                        String value();
                        String EntryPoint() default "";
                        CharSet.__Enum CharSet() default CharSet.__Enum.Ansi;
                        CallingConvention.__Enum CallingConvention() default CallingConvention.__Enum.Winapi;
                        boolean SetLastError() default false;
                    }

                }
                """),
            new("cli.System.Runtime.InteropServices.CallingConvention", """
                package cli.System.Runtime.InteropServices;

                public class CallingConvention {

                    public enum __Enum { Winapi, Cdecl }

                }
                """),
            new("cli.System.Runtime.InteropServices.CharSet", """
                package cli.System.Runtime.InteropServices;

                public class CharSet {

                    public enum __Enum { None, Ansi, Unicode, Auto }

                }
                """),
            new("cli.System.Runtime.InteropServices.StructLayoutAttribute", """
                package cli.System.Runtime.InteropServices;

                public class StructLayoutAttribute {

                    @java.lang.annotation.Retention(java.lang.annotation.RetentionPolicy.RUNTIME)
                    public @interface Annotation {
                        LayoutKind.__Enum value();
                        CharSet.__Enum CharSet() default CharSet.__Enum.Ansi;
                    }

                }
                """),
            new("cli.System.Runtime.InteropServices.LayoutKind", """
                package cli.System.Runtime.InteropServices;

                public class LayoutKind {

                    public enum __Enum { Sequential, Explicit, Auto }

                }
                """),
            new("cli.System.Runtime.InteropServices.MarshalAsAttribute", """
                package cli.System.Runtime.InteropServices;

                public class MarshalAsAttribute {

                    @java.lang.annotation.Retention(java.lang.annotation.RetentionPolicy.RUNTIME)
                    public @interface Annotation {
                        UnmanagedType.__Enum value();
                        int SizeConst() default 0;
                    }

                }
                """),
            new("cli.System.Runtime.InteropServices.UnmanagedType", """
                package cli.System.Runtime.InteropServices;

                public class UnmanagedType {

                    public enum __Enum { Struct, ByValTStr, ByValArray, FunctionPtr }

                }
                """),
            new("cli.System.Runtime.InteropServices.InAttribute", """
                package cli.System.Runtime.InteropServices;

                public class InAttribute {

                    @java.lang.annotation.Retention(java.lang.annotation.RetentionPolicy.RUNTIME)
                    public @interface Annotation { }

                }
                """),
            new("cli.System.Runtime.InteropServices.OutAttribute", """
                package cli.System.Runtime.InteropServices;

                public class OutAttribute {

                    @java.lang.annotation.Retention(java.lang.annotation.RetentionPolicy.RUNTIME)
                    public @interface Annotation { }

                }
                """),
            new("cli.System.Runtime.InteropServices.BestFitMappingAttribute", """
                package cli.System.Runtime.InteropServices;

                public class BestFitMappingAttribute {

                    @java.lang.annotation.Retention(java.lang.annotation.RetentionPolicy.RUNTIME)
                    public @interface Annotation {
                        boolean value();
                        boolean ThrowOnUnmappableChar() default false;
                    }

                }
                """),
            new("cli.System.Security.SuppressUnmanagedCodeSecurityAttribute", """
                package cli.System.Security;

                public class SuppressUnmanagedCodeSecurityAttribute {

                    @java.lang.annotation.Retention(java.lang.annotation.RetentionPolicy.RUNTIME)
                    public @interface Annotation { }

                }
                """),
            new("cli.Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid", """
                package cli.Microsoft.Win32.SafeHandles;

                public abstract class SafeHandleZeroOrMinusOneIsInvalid {

                    protected SafeHandleZeroOrMinusOneIsInvalid(boolean ownsHandle) { }

                    protected void SetHandle(cli.System.IntPtr handle) { }

                    protected abstract boolean ReleaseHandle();

                }
                """),
            new("cli.System.MulticastDelegate", """
                package cli.System;

                public abstract class MulticastDelegate { }
                """),
            new("cli.System.Object", """
                package cli.System;

                public class Object { }
                """),
            new("cli.System.IntPtr", """
                package cli.System;

                public final class IntPtr {

                    public IntPtr(int value) { }

                }
                """),
            new("cli.System.ThreadStaticAttribute", """
                package cli.System;

                public class ThreadStaticAttribute {

                    @java.lang.annotation.Retention(java.lang.annotation.RetentionPolicy.RUNTIME)
                    public @interface Annotation { }

                }
                """),
            new("cli.System.ContextBoundObject", """
                package cli.System;

                public abstract class ContextBoundObject { }
                """),
        ];

        /// <summary>
        /// Compiles a class and loads it in a class loader of its own.
        /// </summary>
        /// <param name="name">The name of the class.</param>
        /// <param name="source">Its source, which can use the types of .NET above.</param>
        /// <returns>The class.</returns>
        static java.lang.Class Load(string name, string source)
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit(name, source), .. standIns]);
            c.Compile();
            return new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), c, name).loadClass(name);
        }

        /// <summary>
        /// Calls a few functions of the operating system.
        /// </summary>
        /// <returns>The class that has done it.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static System.WeakReference CallNativeFunctions()
        {
            var c = Load("Imports", """
                import cli.System.Runtime.InteropServices.*;

                public class Imports {

                    @DllImportAttribute.Annotation("kernel32.dll")
                    public static native int GetCurrentProcessId();

                    @DllImportAttribute.Annotation(value = "kernel32.dll", EntryPoint = "lstrlenW", CharSet = CharSet.__Enum.Unicode)
                    public static native int getLength(String text);

                    @DllImportAttribute.Annotation(value = "kernel32.dll", CharSet = CharSet.__Enum.Unicode, SetLastError = true)
                    public static native int GetFileAttributes(String path);

                    @DllImportAttribute.Annotation("libc")
                    public static native int getpid();

                }
                """);

            using var process = Process.GetCurrentProcess();
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
            {
                c.getMethod("GetCurrentProcessId").invoke(null).Should().Be(java.lang.Integer.valueOf(process.Id));
                c.getMethod("getLength", typeof(string)).invoke(null, "h\u00e9llo").Should().Be(java.lang.Integer.valueOf(5));

                var f = c.getMethod("GetFileAttributes", typeof(string));
                f.invoke(null, Path.GetTempPath()).Should().NotBe(java.lang.Integer.valueOf(-1));
                var result = f.invoke(null, Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));
                var error = Marshal.GetLastWin32Error();
                result.Should().Be(java.lang.Integer.valueOf(-1));
                error.Should().Be(2);
            }
            else
            {
                c.getMethod("getpid").invoke(null).Should().Be(java.lang.Integer.valueOf(process.Id));
            }

            return Unloading.Track(c);
        }

        /// <summary>
        /// A class can call native functions, and still goes away.
        /// </summary>
        [TestMethod]
        public void CanCallNativeFunctions()
        {
            Unloading.ShouldGoAway(CallNativeFunctions());
        }

        /// <summary>
        /// Lets native functions read and write a structure.
        /// </summary>
        /// <returns>The class that has done it.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference PassStructure()
        {
            var c = Load("Times", """
                import cli.System.Runtime.InteropServices.*;

                public class Times {

                    @StructLayoutAttribute.Annotation(LayoutKind.__Enum.Sequential)
                    public static final class SystemTime extends cli.System.Object {
                        public short year = 2001, month = 2, dayOfWeek, day = 3, hour = 4, minute = 5, second = 6, milliseconds;
                    }

                    @DllImportAttribute.Annotation("kernel32.dll")
                    static native boolean SystemTimeToFileTime(SystemTime time, long[] fileTime);

                    @DllImportAttribute.Annotation("kernel32.dll")
                    static native boolean FileTimeToSystemTime(long[] fileTime, SystemTime time);

                    public static Object addSecond() {
                        SystemTime time = new SystemTime();
                        long[] fileTime = new long[1];
                        SystemTimeToFileTime(time, fileTime);
                        fileTime[0] += 10000000;
                        FileTimeToSystemTime(fileTime, time);
                        return time.year + "-" + time.month + "-" + time.day + " " + time.hour + ":" + time.minute + ":" + time.second;
                    }

                }
                """);

            c.getMethod("addSecond").invoke(null).Should().Be("2001-2-3 4:5:7");
            return Unloading.Track(c);
        }

        /// <summary>
        /// Java declares a structure as a class with a layout.
        /// </summary>
        [TestMethod]
        public void CanPassStructureToNativeFunction()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                Unloading.ShouldGoAway(PassStructure());
        }

        /// <summary>
        /// Loads a class with a structure and a native function that copies memory into it.
        /// </summary>
        /// <returns>The class.</returns>
        static java.lang.Class LoadPoints()
        {
            return Load("Points", """
                import cli.System.Runtime.InteropServices.*;

                public class Points {

                    @StructLayoutAttribute.Annotation(LayoutKind.__Enum.Sequential)
                    public static class Point extends cli.System.Object {
                        public int x = 1, y = 2;
                    }

                    public static class NamedPoint extends Point {
                        public String name = "name";
                    }

                    // returns the address of the target
                    @DllImportAttribute.Annotation(value = "msvcrt.dll", CallingConvention = CallingConvention.__Enum.Cdecl)
                    public static native cli.System.IntPtr memmove(Point target, int[] source, cli.System.IntPtr size);

                }
                """);
        }

        /// <summary>
        /// Calls the native function of <see cref="LoadPoints"/>.
        /// </summary>
        /// <param name="points">The class with the native function.</param>
        /// <param name="target">The structure, or <c>null</c>.</param>
        /// <param name="source">What to copy.</param>
        /// <returns>The address that the native function got for the structure.</returns>
        static object CopyToPoint(java.lang.Class points, object target, params int[] source)
        {
            var point = points.getClassLoader().loadClass("Points$Point");
            return points.getMethod("memmove", point, typeof(int[]), typeof(IntPtr)).invoke(null, target, source, (IntPtr)(source.Length * sizeof(int)));
        }

        /// <summary>
        /// A native function can keep the address of a structure and write to it later, for example when it reads a file in the background. So it
        /// needs the object itself, and not a copy that is gone after the call.
        /// </summary>
        [TestMethod]
        public void NativeFunctionGetsStructureItself()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) == false)
                return;

            var c = LoadPoints();
            var point = c.getClassLoader().loadClass("Points$Point").newInstance();
            var handle = GCHandle.Alloc(point, GCHandleType.Pinned);

            try
            {
                CopyToPoint(c, point, 3, 4).Should().Be(handle.AddrOfPinnedObject());
            }
            finally
            {
                handle.Free();
            }

            ikvm.runtime.Util.getClassFromObject(point).getField("x").getInt(point).Should().Be(3);
            ikvm.runtime.Util.getClassFromObject(point).getField("y").getInt(point).Should().Be(4);
        }

        /// <summary>
        /// The fields of a structure come first in an object of a subclass, so a native function can use that as well.
        /// </summary>
        [TestMethod]
        public void CanPassObjectOfSubclassAsStructure()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) == false)
                return;

            var c = LoadPoints();
            var named = c.getClassLoader().loadClass("Points$NamedPoint");
            var point = named.newInstance();
            CopyToPoint(c, point, 3, 4);

            named.getField("x").getInt(point).Should().Be(3);
            named.getField("y").getInt(point).Should().Be(4);
            named.getField("name").get(point).Should().Be("name");
        }

        /// <summary>
        /// A native function gets a null pointer for a structure that is <c>null</c>.
        /// </summary>
        [TestMethod]
        public void CanPassNullAsStructure()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows))
                CopyToPoint(LoadPoints(), null).Should().Be(IntPtr.Zero);
        }

        /// <summary>
        /// Two native methods can have the same name and only differ in the structure that they take.
        /// </summary>
        [TestMethod]
        public void CanOverloadNativeFunctionForStructures()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) == false)
                return;

            var c = Load("Clock", """
                import cli.System.Runtime.InteropServices.*;

                public class Clock {

                    @StructLayoutAttribute.Annotation(LayoutKind.__Enum.Sequential)
                    public static class SystemTime extends cli.System.Object {
                        public short year, month, dayOfWeek, day, hour, minute, second, milliseconds;
                    }

                    @StructLayoutAttribute.Annotation(LayoutKind.__Enum.Sequential)
                    public static class FileTime extends cli.System.Object {
                        public long value;
                    }

                    @DllImportAttribute.Annotation(value = "kernel32.dll", EntryPoint = "GetSystemTime")
                    static native void read(SystemTime time);

                    @DllImportAttribute.Annotation(value = "kernel32.dll", EntryPoint = "GetSystemTimeAsFileTime")
                    static native void read(FileTime time);

                    public static int getYear() {
                        SystemTime time = new SystemTime();
                        read(time);
                        return time.year;
                    }

                    public static long getFileTime() {
                        FileTime time = new FileTime();
                        read(time);
                        return time.value;
                    }

                }
                """);

            var before = DateTime.UtcNow;
            var year = ((java.lang.Integer)c.getMethod("getYear").invoke(null)).intValue();
            var fileTime = ((java.lang.Long)c.getMethod("getFileTime").invoke(null)).longValue();
            year.Should().BeInRange(before.Year, DateTime.UtcNow.Year);
            DateTime.FromFileTimeUtc(fileTime).Should().BeCloseTo(before, TimeSpan.FromMinutes(1));
        }

        /// <summary>
        /// .NET copies a structure that has other fields than numbers. What a native function writes to the copy only comes back if the method asks
        /// for it.
        /// </summary>
        [TestMethod]
        public void CanPassStructureWithTextToNativeFunction()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) == false)
                return;

            var c = Load("Entries", """
                import cli.System.Runtime.InteropServices.*;

                public class Entries {

                    @StructLayoutAttribute.Annotation(LayoutKind.__Enum.Sequential)
                    public static class Entry extends cli.System.Object {
                        public long number = 5;
                        public String text = "five";
                        public boolean odd = true;
                    }

                    // the function takes one value after another from memory, as the format says
                    @DllImportAttribute.Annotation(value = "msvcrt.dll", CallingConvention = CallingConvention.__Enum.Cdecl)
                    static native int vsprintf(byte[] target, String format, Entry values);

                    // the function writes the time over the number
                    @DllImportAttribute.Annotation("kernel32.dll")
                    static native void GetSystemTimeAsFileTime(Entry entry);

                    @DllImportAttribute.Annotation(value = "kernel32.dll", EntryPoint = "GetSystemTimeAsFileTime")
                    static native void getTime(@InAttribute.Annotation @OutAttribute.Annotation Entry entry);

                    public static Object format() throws Exception {
                        byte[] target = new byte[100];
                        int length = vsprintf(target, "%I64d %s %d", new Entry());
                        return new String(target, 0, length, "US-ASCII");
                    }

                    public static Object isUnchanged() {
                        Entry entry = new Entry();
                        String text = entry.text = "\u1234";
                        GetSystemTimeAsFileTime(entry);
                        return entry.number == 5 && entry.text == text && entry.odd;
                    }

                    public static Object isChanged() {
                        Entry entry = new Entry();
                        getTime(entry);
                        return entry.number > 5 && entry.text.equals("five") && entry.odd;
                    }

                }
                """);

            c.getMethod("format").invoke(null).Should().Be("5 five 1");
            c.getMethod("isUnchanged").invoke(null).Should().Be(java.lang.Boolean.TRUE);
            c.getMethod("isChanged").invoke(null).Should().Be(java.lang.Boolean.TRUE);
        }

        /// <summary>
        /// A structure can contain another one, and annotations say what native code gets for a field.
        /// </summary>
        [TestMethod]
        public void CanPassStructureInsideStructureToNativeFunction()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) == false)
                return;

            var c = Load("Labels", """
                import cli.System.Runtime.InteropServices.*;

                public class Labels {

                    @StructLayoutAttribute.Annotation(value = LayoutKind.__Enum.Sequential, CharSet = CharSet.__Enum.Unicode)
                    public static class Text extends cli.System.Object {

                        // the characters are in the structure itself, which has room for 100 of them
                        @MarshalAsAttribute.Annotation(value = UnmanagedType.__Enum.ByValTStr, SizeConst = 100)
                        public String value = "abc";

                    }

                    @StructLayoutAttribute.Annotation(LayoutKind.__Enum.Sequential)
                    public static class Label extends cli.System.Object {

                        public long number = 1;

                        @MarshalAsAttribute.Annotation(UnmanagedType.__Enum.Struct)
                        public Text text = new Text();

                        public long color = 2;

                    }

                    @DllImportAttribute.Annotation(value = "msvcrt.dll", CallingConvention = CallingConvention.__Enum.Cdecl)
                    static native cli.System.IntPtr memcpy(long[] target, Label source, cli.System.IntPtr size);

                    public static long[] copy() {
                        long[] target = new long[27];
                        memcpy(target, new Label(), new cli.System.IntPtr(27 * 8));
                        return target;
                    }

                }
                """);

            var copy = (long[])c.getMethod("copy").invoke(null);
            copy[0].Should().Be(1);
            copy[1].Should().Be('a' | 'b' << 16 | (long)'c' << 32);
            copy[26].Should().Be(2);
        }

        /// <summary>
        /// Java can also have a class of its own for a handle.
        /// </summary>
        [TestMethod]
        public void CanPassHandleToNativeFunction()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) == false)
                return;

            var c = Load("Events", """
                import cli.System.Runtime.InteropServices.*;

                public class Events {

                    public static class Event extends cli.Microsoft.Win32.SafeHandles.SafeHandleZeroOrMinusOneIsInvalid {

                        public Event(cli.System.IntPtr handle) {
                            super(false);
                            SetHandle(handle);
                        }

                        protected boolean ReleaseHandle() { return true; }

                    }

                    @DllImportAttribute.Annotation("kernel32.dll")
                    public static native boolean SetEvent(Event e);

                }
                """);

            using var e = new ManualResetEvent(false);
            var type = c.getClassLoader().loadClass("Events$Event");
            var handle = type.getConstructor(typeof(IntPtr)).newInstance(e.SafeWaitHandle.DangerousGetHandle());
            c.getMethod("SetEvent", type).invoke(null, handle).Should().Be(java.lang.Boolean.TRUE);
            e.WaitOne(0).Should().BeTrue();
        }

        /// <summary>
        /// .NET Framework can't make a function pointer for a delegate type of such a class, but it doesn't need one for <c>null</c>.
        /// </summary>
        [TestMethod]
        public void CanPassNullAsCallback()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) == false)
                return;

            var c = Load("Optional", """
                import cli.System.Runtime.InteropServices.*;

                public class Optional {

                    public static final class Callback extends cli.System.MulticastDelegate {

                        public interface Method { void Invoke(); }

                        public Callback(Method method) { }

                        public native void Invoke();

                    }

                    // returns the address of the target
                    @DllImportAttribute.Annotation(value = "msvcrt.dll", CallingConvention = CallingConvention.__Enum.Cdecl)
                    static native cli.System.IntPtr memmove(@MarshalAsAttribute.Annotation(UnmanagedType.__Enum.FunctionPtr) Callback target, byte[] source, cli.System.IntPtr size);

                    public static Object call() {
                        return memmove(null, new byte[1], new cli.System.IntPtr(0));
                    }

                }
                """);

            c.getMethod("call").invoke(null).Should().Be(IntPtr.Zero);
        }

        /// <summary>
        /// A structure that .NET refuses is only an error where it is used, and the error has to name it.
        /// </summary>
        [TestMethod]
        public void CanUseClassWithWrongStructure()
        {
            if (RuntimeInformation.IsOSPlatform(OSPlatform.Windows) == false)
                return;

            var c = Load("Wrong", """
                import cli.System.Runtime.InteropServices.*;

                public class Wrong {

                    // in an explicit layout each field needs an offset
                    @StructLayoutAttribute.Annotation(LayoutKind.__Enum.Explicit)
                    public static class Structure extends cli.System.Object {
                        public int field;
                    }

                    @DllImportAttribute.Annotation("kernel32.dll")
                    public static native int GetCurrentProcessId();

                    @DllImportAttribute.Annotation("kernel32.dll")
                    static native void GetSystemTime(Structure structure);

                }
                """);

            using var process = Process.GetCurrentProcess();
            c.getMethod("GetCurrentProcessId").invoke(null).Should().Be(java.lang.Integer.valueOf(process.Id));

            var structure = c.getClassLoader().loadClass("Wrong$Structure");
            FluentActions.Invoking(() => structure.newInstance()).Should().Throw<Exception>().WithInnerException<TypeLoadException>().WithMessage("*Wrong$Structure*");
        }

#if NETFRAMEWORK

        /// <summary>
        /// A native function that .NET Framework can't call for such a class is no reason to refuse the whole class.
        /// </summary>
        [TestMethod]
        public void CanUseClassWithUnsupportedNativeFunctions()
        {
            var c = Load("Unsupported", """
                import cli.System.Runtime.InteropServices.*;

                public class Unsupported {

                    @DllImportAttribute.Annotation("kernel32.dll")
                    public static native int GetCurrentProcessId();

                    @DllImportAttribute.Annotation("kernel32.dll")
                    public static native Unsupported GetCurrentProcess();

                    @DllImportAttribute.Annotation("kernel32.dll")
                    public static native boolean CloseHandle(Unsupported object);

                }
                """);

            using var process = Process.GetCurrentProcess();
            c.getMethod("GetCurrentProcessId").invoke(null).Should().Be(java.lang.Integer.valueOf(process.Id));

            var getter = c.getMethod("GetCurrentProcess");
            FluentActions.Invoking(() => getter.invoke(null)).Should().Throw<java.lang.reflect.InvocationTargetException>()
                .Which.getCause().Should().BeOfType<java.lang.UnsatisfiedLinkError>()
                .Which.getMessage().Should().StartWith("Unsupported.GetCurrentProcess()LUnsupported; returns ");

            var close = c.getMethod("CloseHandle", c);
            FluentActions.Invoking(() => close.invoke(null, c.newInstance())).Should().Throw<java.lang.reflect.InvocationTargetException>()
                .Which.getCause().Should().BeOfType<NotSupportedException>();
        }

        /// <summary>
        /// .NET can't marshal a generic structure, and nobody knows what native code expects for a class that isn't there. The method that does the
        /// P/Invoke can't have them in its signature, and anything else in their place could end the process.
        /// </summary>
        [TestMethod]
        public void CannotPassUnsupportedStructuresToNativeFunction()
        {
            const string structure = "KeyValuePair$$00602_$$$_La__Value_$$_J_$$$$_";

            var c = new InMemoryCompiler([
                .. standIns,
                new("cli.System.Collections.Generic." + structure, $"package cli.System.Collections.Generic; public class {structure} {{ public {structure}(a.Value key, long value) {{ }} }}"),
                new("a.Value", "package a; public class Value { }"),
                new("missing.Structure", "package missing; public class Structure { }"),
                new("b.User", $$"""
                    package b;

                    import cli.System.Collections.Generic.*;
                    import cli.System.Runtime.InteropServices.*;

                    public class User {

                        @DllImportAttribute.Annotation("kernel32.dll")
                        public static native int GetCurrentProcessId();

                        @DllImportAttribute.Annotation("kernel32.dll")
                        static native void GetSystemTime({{structure}} time);

                        @DllImportAttribute.Annotation("kernel32.dll")
                        static native void GetSystemTime({{structure}}[] time);

                        @DllImportAttribute.Annotation("kernel32.dll")
                        static native void GetSystemTime(missing.Structure time);

                        public static void passGeneric() { GetSystemTime(new {{structure}}(null, 5)); }

                        public static void passGenericArray() { GetSystemTime(new {{structure}}[] { new {{structure}}(null, 5) }); }

                        public static void passMissing() { GetSystemTime((missing.Structure)null); }

                    }
                    """),
            ]);
            c.Compile();

            // a class loader only finds the name of a generic type if it knows the parts of the name already
            var loader = CompiledClassLoader.CreateChain(c, "a.", "b.");
            foreach (var name in new[] { "a.Value", "cli.System.Collections.Generic.KeyValuePair$$00602" })
                java.lang.Class.forName(name, false, loader);

            using var process = Process.GetCurrentProcess();
            var user = loader.loadClass("b.User");
            user.getMethod("GetCurrentProcessId").invoke(null).Should().Be(java.lang.Integer.valueOf(process.Id));

            foreach (var (name, message) in new[] { ("passGeneric", ")V takes a generic structure "), ("passGenericArray", ")V takes a generic structure "), ("passMissing", ")V has a class in its signature that wasn't found") })
                FluentActions.Invoking(() => user.getMethod(name).invoke(null)).Should().Throw<java.lang.reflect.InvocationTargetException>()
                    .Which.getCause().Should().BeOfType<java.lang.UnsatisfiedLinkError>()
                    .Which.getMessage().Should().Contain(message);
        }

        /// <summary>
        /// Gives access to the classes on the stack.
        /// </summary>
        class StackReader : java.lang.SecurityManager
        {

            /// <summary>
            /// Gets the names of the classes on the stack.
            /// </summary>
            /// <returns>The names, the caller of this method first.</returns>
            public string[] GetClassNames() => Array.ConvertAll(getClassContext(), i => i.getName());

        }

        /// <summary>
        /// Java has to find the native method on the stack, and not the one that does the P/Invoke for it.
        /// </summary>
        [TestMethod]
        public void NativeMethodIsOnStackOfCallback()
        {
            // this function of the C library calls every function in a table
            var c = Load("Callbacks", """
                import cli.System.Runtime.InteropServices.*;

                public class Callbacks {

                    @DllImportAttribute.Annotation(value = "msvcrt.dll", CallingConvention = CallingConvention.__Enum.Cdecl)
                    static native void _initterm(cli.System.IntPtr begin, cli.System.IntPtr end);

                    public static void call(cli.System.IntPtr begin, cli.System.IntPtr end) {
                        _initterm(begin, end);
                    }

                }
                """);

            string[] methods = null;
            string[] classes = null;
            var callback = new ThreadStart(() =>
            {
                methods = Array.ConvertAll(new java.lang.Throwable().getStackTrace(), i => i.getClassName() + "." + i.getMethodName());
                classes = new StackReader().GetClassNames();
            });

            var table = Marshal.AllocHGlobal(IntPtr.Size);

            try
            {
                Marshal.WriteIntPtr(table, Marshal.GetFunctionPointerForDelegate(callback));
                c.getMethod("call", typeof(IntPtr), typeof(IntPtr)).invoke(null, table, table + IntPtr.Size);
                GC.KeepAlive(callback);
            }
            finally
            {
                Marshal.FreeHGlobal(table);
            }

            methods.Where(i => i.StartsWith("Callbacks.") || i.StartsWith("__<")).Should().Equal("Callbacks._initterm", "Callbacks.call");
            classes.Where(i => i == "Callbacks" || i.StartsWith("__<")).Should().Equal("Callbacks", "Callbacks");
        }

        /// <summary>
        /// Some attributes of a class are about its native functions, so they also have to count for what does the P/Invokes.
        /// </summary>
        [TestMethod]
        public void AttributesOfClassCountForNativeFunctions()
        {
            var c = Load("Attributes", """
                import cli.System.Runtime.InteropServices.*;

                public class Attributes {

                    @cli.System.Security.SuppressUnmanagedCodeSecurityAttribute.Annotation
                    public static class Unchecked {

                        @DllImportAttribute.Annotation("kernel32.dll")
                        public static native int GetTickCount();

                    }

                    @BestFitMappingAttribute.Annotation(value = false, ThrowOnUnmappableChar = true)
                    public static class Exact {

                        @DllImportAttribute.Annotation("kernel32.dll")
                        public static native int lstrlenA(String text);

                    }

                }
                """);

            // the first call links the method, which needs more permissions than the calls after it
            var getTickCount = GetCaller<Func<int>>(c, "Attributes$Unchecked", "GetTickCount");
            getTickCount();
            new PermissionSet(PermissionState.None).PermitOnly();

            try
            {
                getTickCount();
            }
            finally
            {
                CodeAccessPermission.RevertPermitOnly();
            }

            // no ANSI code page has this character
            var lstrlen = GetCaller<Func<string, int>>(c, "Attributes$Exact", "lstrlenA");
            lstrlen("text").Should().Be(4);
            FluentActions.Invoking(() => lstrlen("\u1234")).Should().Throw<ArgumentException>();
        }

        /// <summary>
        /// Makes a delegate for a method, so that nothing of Java is between the test and the method.
        /// </summary>
        /// <typeparam name="T">The type of the delegate.</typeparam>
        /// <param name="c">A class of the class loader.</param>
        /// <param name="type">The name of the class with the method.</param>
        /// <param name="method">The name of the static method.</param>
        /// <returns>The delegate.</returns>
        static T GetCaller<T>(java.lang.Class c, string type, string method)
            where T : Delegate
        {
            var o = c.getClassLoader().loadClass(type).newInstance();
            return (T)Delegate.CreateDelegate(typeof(T), o.GetType().GetMethod(method));
        }

        /// <summary>
        /// Every type in the assembly that stays loaded makes it slower to add another one. So a class adds one, however many native functions it has.
        /// </summary>
        [TestMethod]
        public void NativeFunctionsOfClassShareOneType()
        {
            var module = JVM.Context.ClassLoaderFactory.GetBootstrapClassLoader().GetTypeWrapperFactory().ModuleBuilder;
            var before = module.GetTypes().Count(t => t.Name.StartsWith(NestedTypeName.PInvoke, StringComparison.Ordinal));

            Load("Several", """
                import cli.System.Runtime.InteropServices.*;

                public class Several {

                    @DllImportAttribute.Annotation("kernel32.dll")
                    static native int GetTickCount();

                    @DllImportAttribute.Annotation("kernel32.dll")
                    static native int GetCurrentThreadId();

                    @DllImportAttribute.Annotation(value = "kernel32.dll", EntryPoint = "lstrlenW", CharSet = CharSet.__Enum.Unicode)
                    static native int getLength(String text);

                    @DllImportAttribute.Annotation(value = "kernel32.dll", EntryPoint = "lstrlenA")
                    static native int getLength(byte[] text);

                }
                """).newInstance();

            module.GetTypes().Count(t => t.Name.StartsWith(NestedTypeName.PInvoke, StringComparison.Ordinal)).Should().Be(before + 1);
        }

        /// <summary>
        /// A structure is declared twice, once for the objects of Java and once for the native function. If .NET passes a copy, it takes the size of the copy
        /// from the second declaration and the fields from the first one. So both need the same size, whatever class a field has.
        /// </summary>
        [TestMethod]
        public void StructureHasSameSizeForNativeFunction()
        {
            var module = JVM.Context.ClassLoaderFactory.GetBootstrapClassLoader().GetTypeWrapperFactory().ModuleBuilder;
            var before = module.GetTypes();

            var c = Load("Shapes", """
                import cli.System.Runtime.InteropServices.*;

                public class Shapes {

                    @StructLayoutAttribute.Annotation(LayoutKind.__Enum.Sequential)
                    public static class Small extends cli.System.Object {
                        public byte value;
                    }

                    // has no layout for .NET, so native code gets pointers to its objects
                    public static class Extended extends Small { }

                    @StructLayoutAttribute.Annotation(LayoutKind.__Enum.Sequential)
                    public static class Shape extends cli.System.Object {

                        static int count = 1;

                        public String text = "text";
                        public Small small;
                        public Extended extended;
                        public Shapes object;

                        @MarshalAsAttribute.Annotation(value = UnmanagedType.__Enum.ByValArray, SizeConst = 3)
                        public Small[] array;

                        public long end = 5;

                    }

                    @DllImportAttribute.Annotation(value = "msvcrt.dll", CallingConvention = CallingConvention.__Enum.Cdecl)
                    public static native cli.System.IntPtr memcpy(long[] target, Shape source, cli.System.IntPtr size);

                }
                """);

            var shape = c.getClassLoader().loadClass("Shapes$Shape");
            var memcpy = c.getMethod("memcpy", typeof(long[]), shape, typeof(IntPtr));
            var o = shape.newInstance();
            var size = Marshal.SizeOf(o);
            Marshal.SizeOf(module.GetTypes().Except(before).Single(t => t.GetField("text") != null)).Should().Be(size);

            var target = new long[size / sizeof(long)];
            memcpy.invoke(null, target, o, (IntPtr)size);
            target.Last().Should().Be(5);
        }

#endif

        /// <summary>
        /// A static field can have a value for each thread, except on .NET Framework, where the class has to be refused with a clear message.
        /// </summary>
        [TestMethod]
        public void CanHaveThreadStaticField()
        {
            const string name = "ThreadStatics";
            const string source = """
                public class ThreadStatics {

                    @cli.System.ThreadStaticAttribute.Annotation
                    static int value;

                    public static Object use() throws Exception {
                        value = 5;
                        int[] other = { -1 };
                        Thread thread = new Thread(() -> other[0] = value);
                        thread.start();
                        thread.join();
                        return other[0] + " " + value;
                    }

                }
                """;

#if NETFRAMEWORK
            // .NET Framework doesn't support them in an assembly that can be unloaded
            FluentActions.Invoking(() => Load(name, source)).Should().Throw<java.lang.VerifyError>().WithMessage("Field ThreadStatics.value *");
#else
            Load(name, source).getMethod("use").invoke(null).Should().Be("0 5");
#endif
        }

        /// <summary>
        /// .NET ignores the attribute on a field that isn't static, and so does IKVM.
        /// </summary>
        [TestMethod]
        public void CanHaveInstanceFieldWithThreadStaticAttribute()
        {
            var c = Load("InstanceField", """
                public class InstanceField {

                    @cli.System.ThreadStaticAttribute.Annotation
                    int value = 5;

                    public static Object use() { return new InstanceField().value; }

                }
                """);

            c.getMethod("use").invoke(null).Should().Be(java.lang.Integer.valueOf(5));
        }

        /// <summary>
        /// A class can extend this class of .NET, except on .NET Framework, where it has to be refused with a clear message.
        /// </summary>
        [TestMethod]
        public void CanExtendContextBoundObject()
        {
            const string name = "ContextBound";
            const string source = """
                public class ContextBound extends cli.System.ContextBoundObject {

                    int value = 5;

                    public static Object use() { return new ContextBound().value; }

                }
                """;

#if NETFRAMEWORK
            // .NET Framework doesn't support them in an assembly that can be unloaded
            FluentActions.Invoking(() => Load(name, source)).Should().Throw<java.lang.VerifyError>().WithMessage("Class ContextBound *");
#else
            Load(name, source).getMethod("use").invoke(null).Should().Be(java.lang.Integer.valueOf(5));
#endif
        }

        /// <summary>
        /// A class of a third class loader can also be the type argument of a generic type in the signature of a member.
        /// </summary>
        [TestMethod]
        public void CanUseMemberWithListOfThirdClassLoader()
        {
            const string list = "List$$00601_$$$_La__Value_$$$$_";

            var c = new InMemoryCompiler([
                new("cli.System.Collections.Generic." + list, $"package cli.System.Collections.Generic; public class {list} {{ }}"),
                new("a.Value", "package a; public class Value { }"),
                new("b.Member", $"package b; import cli.System.Collections.Generic.*; public class Member {{ public static {list} values = new {list}(); }}"),
                new("c.User", "package c; public class User { public static Object use() { return b.Member.values; } }"),
            ]);
            c.Compile();

            // a class loader only finds the name of a generic type if it knows the parts of the name already
            var members = CompiledClassLoader.CreateChain(c, "a.", "b.");
            var users = new CompiledClassLoader(members, c, "c.");
            foreach (var loader in new[] { members, users })
                foreach (var name in new[] { "a.Value", "cli.System.Collections.Generic.List$$00601" })
                    java.lang.Class.forName(name, false, loader);

            users.loadClass("c.User").getMethod("use").invoke(null).Should().BeAssignableTo<System.Collections.IList>();
        }

        /// <summary>
        /// A delegate type can be written in Java, and have an argument of a third class loader.
        /// </summary>
        [TestMethod]
        public void CanCreateDelegateWithArgumentOfThirdClassLoader()
        {
            var c = new InMemoryCompiler([
                new("cli.System.MulticastDelegate", "package cli.System; public abstract class MulticastDelegate { }"),
                new("a.Value", "package a; public class Value { }"),
                new("b.Handler", """
                    package b;

                    public final class Handler extends cli.System.MulticastDelegate {

                        public interface Method { void Invoke(a.Value v); }

                        public Handler(Method m) { }

                        public native void Invoke(a.Value v);

                    }
                    """),
                new("b.Target", "package b; public class Target implements Handler.Method { public void Invoke(a.Value v) { } }"),
                new("c.User", "package c; import b.*; public class User { public static Object use() { return new Handler(new Target()); } }"),
            ]);
            c.Compile();

            CompiledClassLoader.CreateChain(c, "a.", "b.", "c.").loadClass("c.User").getMethod("use").invoke(null).Should().BeAssignableTo<System.Delegate>();
        }

    }

}
