using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

using FluentAssertions;

using IKVM.Java.Tests.Util;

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
                        boolean SetLastError() default false;
                    }

                }
                """),
            new("cli.System.Runtime.InteropServices.CharSet", """
                package cli.System.Runtime.InteropServices;

                public class CharSet {

                    public enum __Enum { None, Ansi, Unicode, Auto }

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

        static java.lang.Class Load(string name, string source)
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit(name, source), .. standIns]);
            c.Compile();
            return new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), c, name).loadClass(name);
        }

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
                f.invoke(null, Path.Combine(Path.GetTempPath(), Path.GetRandomFileName())).Should().Be(java.lang.Integer.valueOf(-1));
                Marshal.GetLastWin32Error().Should().Be(2);
            }
            else
            {
                c.getMethod("getpid").invoke(null).Should().Be(java.lang.Integer.valueOf(process.Id));
            }

            return Unloading.Track(c);
        }

        [TestMethod]
        public void CanCallNativeFunctions()
        {
            Unloading.ShouldGoAway(CallNativeFunctions());
        }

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
