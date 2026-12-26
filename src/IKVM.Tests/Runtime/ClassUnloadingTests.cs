using System;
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

        const string ClassName = "ikvm.tests.runtime.ClassUnloadingTests";

        static string directory;

        [ClassInitialize]
        public static void Initialize(TestContext context)
        {
            using var s = new StreamReader(typeof(ClassUnloadingTests).Assembly.GetManifestResourceStream("IKVM.Tests.Runtime.ClassUnloadingTests.java"));
            var c = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, s.ReadToEnd())]);
            c.Compile();
            c.WriteClasses(directory = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName()));
        }

        [ClassCleanup]
        public static void Cleanup()
        {
            Directory.Delete(directory, true);
        }

        /// <summary>
        /// Calls the method with the specified name in a class loader of its own.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="expected"></param>
        /// <returns>References to the class loader and the class.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference[] Use(string name, string expected)
        {
            var l = new java.net.URLClassLoader([new java.io.File(directory).toURI().toURL()], java.lang.ClassLoader.getSystemClassLoader());
            var c = l.loadClass(ClassName);
            c.getClassLoader().Should().BeSameAs(l);
            c.getMethod(name).invoke(null).ToString().Should().Be(expected);
            return [new WeakReference(l), new WeakReference(c)];
        }

        /// <summary>
        /// The Java side of this test has one method for each of the uses.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="expected"></param>
        [TestMethod]
        [DataRow("load", "loaded")]
        [DataRow("statics", "2")]
#if NET
        // on .NET Framework the thread keeps the value, and with it the class, as in HotSpot
        [DataRow("threadLocal", "7")]
#endif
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
            new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), c).loadClass("Ordinary").newInstance().GetType().IsCollectible.Should().BeTrue();
            CompiledClassLoader.DefineInSystemClassLoader(c, "Ordinary").newInstance().GetType().IsCollectible.Should().BeFalse();
        }

#endif

    }

}
