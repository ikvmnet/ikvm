using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.CompilerServices;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Tests that the classes of a class loader go away with it, however they were used.
    /// </summary>
    [TestClass]
    public class ClassUnloadingTests
    {

        /// <summary>
        /// Name of the class of Java that the tests load. It is in the file ClassUnloadingTests.java.
        /// </summary>
        const string ClassName = "ikvm.tests.runtime.ClassUnloadingTests";

        /// <summary>
        /// The directory with the class files, which URLClassLoader reads.
        /// </summary>
        static string directory;

        /// <summary>
        /// Compiles the class of Java.
        /// </summary>
        /// <param name="context">Not used.</param>
        [ClassInitialize]
        public static void Initialize(TestContext context)
        {
            using var s = new StreamReader(typeof(ClassUnloadingTests).Assembly.GetManifestResourceStream("IKVM.Tests.Runtime.ClassUnloadingTests.java"));
            var c = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, s.ReadToEnd())]);
            c.Compile();
            c.WriteClasses(directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));
        }

        /// <summary>
        /// Deletes the class files.
        /// </summary>
        [ClassCleanup]
        public static void Cleanup()
        {
            Directory.Delete(directory, true);
        }

        /// <summary>
        /// Calls the method with the specified name in a class loader of its own.
        /// </summary>
        /// <param name="name">The method.</param>
        /// <param name="expected">What it has to return, as text.</param>
        /// <returns>References to the class loader and the class.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference[] Use(string name, string expected)
        {
            var l = new java.net.URLClassLoader([new java.io.File(directory).toURI().toURL()], java.lang.ClassLoader.getSystemClassLoader());
            var c = l.loadClass(ClassName);
            c.getClassLoader().Should().BeSameAs(l);
            c.getMethod(name).invoke(null).ToString().Should().Be(expected);
            return [Unloading.Track(l), Unloading.Track(c)];
        }

        /// <summary>
        /// The Java side of this test has one method for each of the uses.
        /// </summary>
        /// <param name="name">The method.</param>
        /// <param name="expected">What it has to return, as text.</param>
        [TestMethod]
        [DataRow("load", "loaded")]
        [DataRow("statics", "2")]
        [DataRow("inner", "29")]
        [DataRow("generics", "7 java.lang.Comparable<" + ClassName + "$Sample>")]
        [DataRow("enums", "{RED=1, GREEN=2}[RED, GREEN]")]
        [DataRow("lambdas", "7area 2.0area 1.0")]
        [DataRow("streams", "{7=50}")]
        [DataRow("proxies", "5.0text")]
        [DataRow("annotations", "sampleSample1")]
        [DataRow("reflection", "72")]
        [DataRow("methodHandles", "nnnn")]
        [DataRow("beans", "2")]
        [DataRow("serialization", "7")]
        [DataRow("fieldUpdaters", "3")]
        [DataRow("threads", "7")]
        [DataRow("executors", "7")]
        [DataRow("exceptions", "true")]
        [DataRow("ownExceptions", "OwnExceptionownExceptions")]
        [DataRow("arrays", "Sample[][]1")]
        [DataRow("clones", "7")]
        [DataRow("monitors", "true")]
        [DataRow("privileged", "true")]
        [DataRow("classValues", "Sample")]
        [DataRow("weakMaps", "value")]
        [DataRow("resources", "202")]
        [DataRow("resourceBundles", "text")]
        [DataRow("finalizers", "made")]
        [DataRow("childLoader", "trueloaded")]
        public void ClassesGoAwayWithTheirClassLoader(string name, string expected)
        {
            Unloading.ShouldGoAway(Use(name, expected));
        }

        /// <summary>
        /// As in HotSpot, a thread keeps its values of a static thread local, and with them the class loader of their class.
        /// </summary>
        [TestMethod]
        public void ClassesOfThreadLocalValuesStayUntilTheThreadEnds()
        {
            var references = Array.Empty<WeakReference>();
            var executor = java.util.concurrent.Executors.newSingleThreadExecutor();
            executor.submit(ikvm.runtime.Delegates.toRunnable(() => references = Use("threadLocal", "7"))).get();

            for (int n = 0; n < 5; n++)
                Unloading.Collect();

            references.Should().HaveCount(2).And.AllSatisfy(r => r.IsAlive.Should().BeTrue());

            executor.shutdown();
            executor.awaitTermination(1, java.util.concurrent.TimeUnit.MINUTES).Should().BeTrue();
            Unloading.ShouldGoAway(references);
        }

        /// <summary>
        /// A class in each of three packages that only knows the one before. The other classes are only there to be loaded first.
        /// </summary>
        static readonly Lazy<InMemoryCompiler> chainCompiler = new(() =>
        {
            var c = new InMemoryCompiler([
                new("library.First", "package library; public class First { }"),
                new("library.Library", "package library; public class Library { public String toString() { return \"library\"; } }"),
                new("application.First", "package application; public class First { }"),
                new("application.Application", "package application; public class Application extends library.Library { public String toString() { return \"application \" + super.toString(); } }"),
                new("page.First", "package page; public class First { }"),
                new("page.Page", "package page; public class Page extends application.Application { public String toString() { return \"page \" + super.toString(); } }"),
            ]);

            c.Compile();
            return c;
        });

        /// <summary>
        /// Uses three class loaders of which each only knows its parent.
        /// </summary>
        /// <param name="packages">The order in which the class loaders get their assemblies.</param>
        /// <returns>References to the class loaders.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference[] UseChain(string[] packages)
        {
            var library = new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), chainCompiler.Value, "library.");
            var application = new CompiledClassLoader(library, chainCompiler.Value, "application.");
            var page = new CompiledClassLoader(application, chainCompiler.Value, "page.");
            foreach (var package in packages)
                page.loadClass(package + ".First");

            page.loadClass("page.Page").newInstance().ToString().Should().Be("page application library");
            return [Unloading.Track(library), Unloading.Track(application), Unloading.Track(page)];
        }

        /// <summary>
        /// Up to .NET 9 this can end the process if the classes are unloaded, but only if the finalizers of the assemblies run
        /// in certain orders. The test uses all of them.
        /// </summary>
        [TestMethod]
        public void ClassLoadersThatUseEachOtherGoAwayTogether()
        {
            const string l = "library", a = "application", p = "page";

            var references = new List<WeakReference>();
            for (int n = 0; n < 3; n++)
            {
                foreach (var packages in new string[][] { [l, a, p], [l, p, a], [a, l, p], [a, p, l], [p, l, a], [p, a, l] })
                {
                    references.AddRange(UseChain(packages));
                    Unloading.Collect();
                }
            }

            Unloading.ShouldGoAway(references.ToArray());
        }

        /// <summary>
        /// A class whose objects call a method handle in their finalizers, at a place that has called it before.
        /// </summary>
        static readonly Lazy<InMemoryCompiler> finalizedCompiler = new(() =>
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("Finalized", """
                import java.lang.invoke.*;
                import java.util.Collection;

                public class Finalized {

                    static final MethodHandle NAME;

                    static {
                        try {
                            NAME = MethodHandles.lookup().findVirtual(Finalized.class, "name", MethodType.methodType(String.class));
                        } catch (ReflectiveOperationException e) {
                            throw new Error(e);
                        }
                    }

                    final Collection<Object> names;

                    public Finalized(Collection<Object> names) throws Throwable {
                        this.names = names;
                        invoke();
                    }

                    String name() { return "finalized"; }

                    String invoke() throws Throwable { return (String) NAME.invoke(this); }

                    @Override
                    protected void finalize() {
                        try {
                            names.add(invoke());
                        } catch (Throwable e) {
                            names.add(e.toString());
                        }
                    }

                }
                """)]);

            c.Compile();
            return c;
        });

        /// <summary>
        /// Makes objects with such a finalizer in a class loader of their own.
        /// </summary>
        /// <param name="names">Gets what the finalizers find.</param>
        /// <returns>A reference to the class loader.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference MakeFinalized(java.util.Collection names)
        {
            var loader = new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), finalizedCompiler.Value);
            var constructor = loader.loadClass("Finalized").getConstructor(typeof(java.util.Collection));
            for (int n = 0; n < 5; n++)
                constructor.newInstance(names);

            return Unloading.Track(loader);
        }

        /// <summary>
        /// Everything in a class loader is finalized together, also what a call of <c>MethodHandle.invoke</c> remembers. The
        /// finalizers of its objects can come after that.
        /// </summary>
        [TestMethod]
        public void FinalizersCanInvokeMethodHandlesDuringTheUnload()
        {
            var names = java.util.Collections.synchronizedList(new java.util.ArrayList());
            for (int n = 0; n < 5; n++)
                Unloading.ShouldGoAway(MakeFinalized(names));

            names.toArray().Should().HaveCount(25).And.AllBeEquivalentTo("finalized");
        }

#if NETFRAMEWORK

        /// <summary>
        /// .NET Framework never frees an assembly that has owned a dynamic method. Nothing refers to its types any more,
        /// but their code stays, and two handles of the operating system.
        /// </summary>
        [TestMethod]
        public void NothingRemainsOfClassesWithMethodHandles()
        {
            const int count = 30;

            static int GetHandleCount()
            {
                using var process = Process.GetCurrentProcess();
                return process.HandleCount;
            }

            // the first time, things are loaded that stay for good
            Unloading.ShouldGoAway(Use("methodHandles", "nnnn"));

            var before = GetHandleCount();
            for (int n = 0; n < count; n++)
                Unloading.ShouldGoAway(Use("methodHandles", "nnnn"));

            GetHandleCount().Should().BeLessThan(before + count);
        }

#endif

        /// <summary>
        /// Gets how many bytes this thread has allocated so far.
        /// </summary>
        /// <returns>The number of bytes.</returns>
        static long GetAllocatedBytes()
        {
#if NET
            return GC.GetAllocatedBytesForCurrentThread();
#else
            // .NET Framework 4.8 has the method as well, but the reference assemblies don't
            return (long)typeof(GC).GetMethod("GetAllocatedBytesForCurrentThread").Invoke(null, null);
#endif
        }

        /// <summary>
        /// Many small operations look for the class of an object, so that must not produce garbage.
        /// </summary>
        /// <param name="unloadable">Whether the class can be unloaded.</param>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public void LookingForClassOfObjectDoesNotAllocate(bool unloadable)
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("Plain", "public class Plain { }")]);
            c.Compile();

            var o = unloadable ? new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), c).loadClass("Plain").newInstance() : new java.util.ArrayList();
            ikvm.runtime.Util.getClassFromObject(o).Should().NotBeNull();
            GetAllocatedBytes();

            var before = GetAllocatedBytes();
            for (int n = 0; n < 1000; n++)
                ikvm.runtime.Util.getClassFromObject(o);

            (GetAllocatedBytes() - before).Should().BeLessThan(1000);
        }

#if NET

        /// <summary>
        /// What makes a class unloadable has a cost, so classes that stay for good must do without it.
        /// </summary>
        [TestMethod]
        public void OnlyClassesThatCanBeUnloadedAreCollectible()
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("Ordinary", "public class Ordinary { }")]);
            c.Compile();

            // asks the type of an object, because a type that isn't finished always says that it is collectible
            new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), c).loadClass("Ordinary").newInstance().GetType().IsCollectible.Should().Be(Unloading.IsSupported);
            CompiledClassLoader.DefineInSystemClassLoader(c, "Ordinary").newInstance().GetType().IsCollectible.Should().BeFalse();
        }

#endif

    }

}
