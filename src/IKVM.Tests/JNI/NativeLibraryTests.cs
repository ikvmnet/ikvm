using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Tests.Runtime;

using java.util.concurrent.atomic;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.JNI
{

    /// <summary>
    /// Tests what happens to a native library when the class loader that has loaded it goes away.
    /// </summary>
    [TestClass]
    public class NativeLibraryTests
    {

        /// <summary>
        /// The class that loads the native library and has native methods.
        /// </summary>
        const string Source = """
            package ikvm.tests.jni;

            import java.util.concurrent.atomic.AtomicInteger;

            public class JniTests
            {

                static AtomicInteger unloaded;

                static Runnable unloading;

                final AtomicInteger finalized;

                JniTests(AtomicInteger finalized)
                {
                    this.finalized = finalized;
                }

                public static void use(String path, AtomicInteger finalized, AtomicInteger unloaded, Runnable unloading)
                {
                    JniTests.unloaded = unloaded;
                    JniTests.unloading = unloading;

                    // some of the objects are older than the native library and some are younger
                    JniTests[] objects = new JniTests[200];
                    for (int i = 0; i < objects.length; i++)
                    {
                        if (i == objects.length / 2)
                            System.load(path);

                        objects[i] = new JniTests(finalized);
                    }

                    objects[0].getVersionTest();
                }

                public native void getVersionTest();

                // no library has this one
                public static native void missing();

                protected void finalize()
                {
                    getVersionTest();
                    finalized.incrementAndGet();
                }

                // JNI_OnUnload of the native library calls this
                static void onUnload()
                {
                    if (unloading != null)
                        unloading.run();

                    unloaded.incrementAndGet();
                }

            }
            """;

        /// <summary>
        /// Compiles the class with the native methods.
        /// </summary>
        /// <returns>The compiler that has the class.</returns>
        static InMemoryCompiler Compile()
        {
            var compiler = new InMemoryCompiler([new InMemoryCodeUnit("ikvm.tests.jni.JniTests", Source)]);
            compiler.Compile();
            return compiler;
        }

        /// <summary>
        /// Loads the class with the native methods in a class loader of its own.
        /// </summary>
        /// <param name="compiler">The compiler that has the class.</param>
        /// <returns>The class.</returns>
        static java.lang.Class Load(InMemoryCompiler compiler) => new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), compiler).loadClass("ikvm.tests.jni.JniTests");

        /// <summary>
        /// Uses the native library in a class loader of its own.
        /// </summary>
        /// <param name="compiler">The compiler that has the class.</param>
        /// <param name="path">The native library.</param>
        /// <param name="finalized">Counts the finalizers that have called the library.</param>
        /// <param name="unloaded">Counts how often the library was unloaded.</param>
        /// <param name="unloading">Runs while the library is unloaded, unless it is <c>null</c>.</param>
        /// <returns>References to the class and the class loader.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference[] Use(InMemoryCompiler compiler, string path, AtomicInteger finalized, AtomicInteger unloaded, java.lang.Runnable unloading = null)
        {
            var c = Load(compiler);
            c.getMethod("use", typeof(string), typeof(AtomicInteger), typeof(AtomicInteger), typeof(java.lang.Runnable)).invoke(null, path, finalized, unloaded, unloading);
            return [Unloading.Track(c), Unloading.Track(c.getClassLoader())];
        }

        /// <summary>
        /// Makes a copy of the native library, which is another library than the one that the other tests have loaded.
        /// </summary>
        /// <returns>The path of the copy.</returns>
        static string CopyLibrary()
        {
            var name = java.lang.System.mapLibraryName("ikvm-tests");
            var file = java.lang.System.getProperty("java.library.path").Split(Path.PathSeparator).Select(i => Path.Combine(i, name)).First(File.Exists);
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + "-" + name);
            File.Copy(file, path);
            return path;
        }

        /// <summary>
        /// Deletes a copy of the native library. On Windows this fails as long as the library is loaded.
        /// </summary>
        /// <param name="path">The path of the copy.</param>
        static void DeleteLibrary(string path)
        {
            // a virus scanner can have the file open for a moment
            for (int n = 0; ; n++)
            {
                try
                {
                    File.Delete(path);
                    break;
                }
                catch (Exception e) when (n < 50 && e is IOException or UnauthorizedAccessException)
                {
                    Thread.Sleep(100);
                }
            }
        }

        /// <summary>
        /// The finalizers of a class loader's objects can still call its library. After that, another class loader can load it.
        /// </summary>
        [TestMethod]
        public void IsFreedAfterTheFinalizersOfItsClassLoader()
        {
            Unloading.SkipIfNotSupported();

            var compiler = Compile();
            var path = CopyLibrary();

            // only one class loader can have a library, so the second one gets it because the first one is gone
            for (int i = 0; i < 2; i++)
            {
                var finalized = new AtomicInteger();
                var unloaded = new AtomicInteger();
                Unloading.ShouldGoAway(Use(compiler, path, finalized, unloaded));
                finalized.get().Should().Be(200);
                unloaded.get().Should().Be(1);
            }

            DeleteLibrary(path);
        }

        /// <summary>
        /// The finalizer thread calls JNI_OnUnload, and the function can wait for another thread. That one can still call a native
        /// method for the first time, for which the runtime has to look through the libraries.
        /// </summary>
        [TestMethod]
        public void OtherThreadsCanLookForNativeMethodsDuringJniOnUnload()
        {
            Unloading.SkipIfNotSupported();

            var compiler = Compile();
            var path = CopyLibrary();
            var missing = Load(compiler).getMethod("missing");
            Task search = null;
            var foundOut = false;

            // JNI_OnUnload calls this
            var unloading = ikvm.runtime.Delegates.toRunnable(() =>
            {
                search = Task.Run(() => missing.invoke(null));
                foundOut = Task.WaitAny([search], TimeSpan.FromSeconds(10)) == 0;
            });

            Unloading.ShouldGoAway(Use(compiler, path, new AtomicInteger(), new AtomicInteger(), unloading));
            foundOut.Should().BeTrue();
            search.Exception.InnerException.Should().BeOfType<java.lang.reflect.InvocationTargetException>().Which.getCause().Should().BeOfType<java.lang.UnsatisfiedLinkError>();
            DeleteLibrary(path);
        }

    }

}
