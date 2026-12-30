using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading;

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

        const string Source = """
            package ikvm.tests.jni;

            import java.util.concurrent.atomic.AtomicInteger;

            public class JniTests
            {

                static AtomicInteger unloaded;

                final AtomicInteger finalized;

                JniTests(AtomicInteger finalized)
                {
                    this.finalized = finalized;
                }

                public static void use(String path, AtomicInteger finalized, AtomicInteger unloaded)
                {
                    JniTests.unloaded = unloaded;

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

                protected void finalize()
                {
                    getVersionTest();
                    finalized.incrementAndGet();
                }

                // JNI_OnUnload of the native library calls this
                static void onUnload()
                {
                    unloaded.incrementAndGet();
                }

            }
            """;

        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference[] Use(InMemoryCompiler compiler, string path, AtomicInteger finalized, AtomicInteger unloaded)
        {
            var c = new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), compiler).loadClass("ikvm.tests.jni.JniTests");
            c.getMethod("use", typeof(string), typeof(AtomicInteger), typeof(AtomicInteger)).invoke(null, path, finalized, unloaded);
            return [Unloading.Track(c), Unloading.Track(c.getClassLoader())];
        }

        [TestMethod]
        public void IsFreedAfterTheFinalizersOfItsClassLoader()
        {
            Unloading.SkipIfNotSupported();

            var compiler = new InMemoryCompiler([new InMemoryCodeUnit("ikvm.tests.jni.JniTests", Source)]);
            compiler.Compile();

            // a copy is another library than the one that the other tests have loaded
            var name = java.lang.System.mapLibraryName("ikvm-tests");
            var file = java.lang.System.getProperty("java.library.path").Split(Path.PathSeparator).Select(i => Path.Combine(i, name)).First(File.Exists);
            var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + "-" + name);
            File.Copy(file, path);

            // only one class loader can have a library, so the second one gets it because the first one is gone
            for (int i = 0; i < 2; i++)
            {
                var finalized = new AtomicInteger();
                var unloaded = new AtomicInteger();
                Unloading.ShouldGoAway(Use(compiler, path, finalized, unloaded));
                finalized.get().Should().Be(200);
                unloaded.get().Should().Be(1);
            }

            // fails on Windows as long as the library is loaded, and for a moment if a virus scanner looks at it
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

    }

}
