using System;
using System.Collections.Generic;
using System.Linq;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

#if NET
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
#endif

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Tests that what the runtime remembers about .NET types lives as long as these types, and does not keep the
    /// assemblies of a collectible load context from being unloaded.
    /// </summary>
    [TestClass]
    public class CollectibleAssemblyTests
    {

        public class Sample
        {

            public int Number;

            public string Text { get; set; }

            public List<Sample> GetSamples() => new List<Sample>();

        }

#if NET

        /// <summary>
        /// Is finalized when its assembly is unloaded, if only its own static field refers to it.
        /// </summary>
        public class FinalizedSample : Sample
        {

            public static FinalizedSample Instance;

            public Action<object> Finalizing;

            ~FinalizedSample() => Finalizing?.Invoke(this);

        }

#endif

        static void Collect()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
        }

        static global::java.lang.Class GetClass(Type type) => global::ikvm.runtime.Util.getFriendlyClassFromType(type);

        /// <summary>
        /// Gets the URL of the class file of a generic type, whose port is the ID of the type's class loader.
        /// </summary>
        static global::java.net.URL GetClassFile(Type type)
        {
            var c = GetClass(type);
            var u = c.getClassLoader().getResource(c.getName().Replace('.', '/') + ".class");
            u.getProtocol().Should().Be("ikvmres");
            u.getHost().Should().Be("gen");
            return u;
        }

        static int ReadMagic(global::java.net.URL url)
        {
            using var s = new global::java.io.DataInputStream(url.openStream());
            return s.readInt();
        }

        [TestMethod]
        public void GenericTypesKeepTheirClassLoader()
        {
            var l = GetClass(typeof(List<Sample>)).getClassLoader();
            var i = GetClassFile(typeof(List<Sample>)).getPort();

            for (int n = 0; n < 5; n++)
                Collect();

            GetClass(typeof(List<Sample>)).getClassLoader().Should().BeSameAs(l);
            GetClass(typeof(Dictionary<int, Sample>)).getClassLoader().Should().BeSameAs(l);
            GetClassFile(typeof(Dictionary<int, Sample>)).getPort().Should().Be(i);
            ReadMagic(GetClassFile(typeof(List<Sample>))).Should().Be(unchecked((int)0xCAFEBABE));
        }

#if NET

        /// <summary>
        /// Loads this assembly once more into a context of its own, passes the second <see cref="Sample"/> type to
        /// <paramref name="use"/> and lets the context go.
        /// </summary>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference UseAndUnload(Action<Type> use)
        {
            var c = new AssemblyLoadContext(nameof(CollectibleAssemblyTests), true);
            var t = c.LoadFromAssemblyPath(typeof(Sample).Assembly.Location).GetType(typeof(Sample).FullName, true);
            t.Should().NotBe(typeof(Sample));
            use(t);
            c.Unload();
            return new WeakReference(c);
        }

        static void ShouldBeUnloaded(WeakReference context)
        {
            // some objects take a few collections, because they are held until a finalizer has run
            for (int n = 0; n < 20 && context.IsAlive; n++)
                Collect();

            context.IsAlive.Should().BeFalse();
        }

        [TestMethod]
        public void AssemblyCanBeUnloaded()
        {
            ShouldBeUnloaded(UseAndUnload(type => { }));
        }

        [TestMethod]
        public void AssemblyCanBeUnloadedAfterItsTypesWereUsed()
        {
            ShouldBeUnloaded(UseAndUnload(type =>
            {
                var l = global::ikvm.runtime.AssemblyClassLoader.getAssemblyClassLoader(type.Assembly);
                var c = global::java.lang.Class.forName("cli." + type.FullName.Replace('+', '$'), true, l);
                c.Should().BeSameAs(GetClass(type));
                c.getClassLoader().Should().BeSameAs(l);
                c.getDeclaredFields().Select(i => i.getName()).Should().Contain(nameof(Sample.Number));
                c.getDeclaredMethods().Select(i => i.getName()).Should().Contain(nameof(Sample.GetSamples));
                c.getDeclaredConstructors().Should().ContainSingle();
            }));
        }

        [TestMethod]
        public void AssemblyCanBeUnloadedAfterGenericTypesOverItsTypesWereUsed()
        {
            ShouldBeUnloaded(UseAndUnload(type =>
            {
                var c = GetClass(typeof(List<>).MakeGenericType(type));
                c.getClassLoader().Should().NotBeSameAs(GetClass(typeof(List<Sample>)).getClassLoader());
                c.getClassLoader().loadClass(c.getName()).Should().BeSameAs(c);
                c.getDeclaredMethods().Select(i => i.getName()).Should().Contain(nameof(List<Sample>.Add));
                GetClass(type).getMethod(nameof(Sample.GetSamples)).getReturnType().Should().BeSameAs(c);
            }));
        }

        [TestMethod]
        public void ClassFilesOfGenericTypesCanBeReadAfterOthersWereUnloaded()
        {
            // the class loader that goes away is older than one that stays, unless another test has created the latter
            var gone = (global::java.net.URL)null;
            var context = UseAndUnload(type => ReadMagic(gone = GetClassFile(typeof(List<>).MakeGenericType(type))).Should().Be(unchecked((int)0xCAFEBABE)));
            var kept = GetClassFile(typeof(List<Sample>));
            ShouldBeUnloaded(context);
            ReadMagic(kept).Should().Be(unchecked((int)0xCAFEBABE));

            // the ID of the one that is gone finds nothing, even if there is a new class loader since
            ShouldBeUnloaded(UseAndUnload(type =>
            {
                GetClassFile(typeof(List<>).MakeGenericType(type)).getPort().Should().NotBe(gone.getPort()).And.NotBe(kept.getPort());
                gone.Invoking(u => u.openStream()).Should().Throw<global::java.io.FileNotFoundException>();
            }));
        }

        [TestMethod]
        public void FinalizersCanUseTheirTypesWhileTheAssemblyIsUnloaded()
        {
            var theUnsafe = ((global::java.lang.Class)typeof(global::sun.misc.Unsafe)).getDeclaredField("theUnsafe");
            theUnsafe.setAccessible(true);
            var u = (global::sun.misc.Unsafe)theUnsafe.get(null);
            var results = new List<object>();

            ShouldBeUnloaded(UseAndUnload(type =>
            {
                var t = type.Assembly.GetType(typeof(FinalizedSample).FullName, true);
                var o = Activator.CreateInstance(t);
                var l = GetClass(typeof(List<>).MakeGenericType(t)).getClassLoader();
                var f = u.objectFieldOffset(GetClass(t).getField(nameof(Sample.Number)));

                t.GetField(nameof(Sample.Number)).SetValue(o, 5);
                t.GetField(nameof(FinalizedSample.Instance)).SetValue(null, o);
                t.GetField(nameof(FinalizedSample.Finalizing)).SetValue(o, new Action<object>(self =>
                {
                    try
                    {
                        results.Add(u.getInt(self, f));
                        results.Add(GetClass(typeof(HashSet<>).MakeGenericType(t)).getClassLoader() == l);

                        // the second time, the finalizers of everything that is unloaded with it have run
                        if (results.Count == 2)
                            GC.ReRegisterForFinalize(self);
                    }
                    catch (Exception e)
                    {
                        results.Add(e.ToString());
                    }
                }));
            }));

            results.Should().Equal(5, true, 5, true);
        }

#endif

    }

}
