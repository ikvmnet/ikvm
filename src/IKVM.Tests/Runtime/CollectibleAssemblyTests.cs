using System;
using System.Collections.Generic;
using System.Linq;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

#if NET
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

using IKVM.Runtime;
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

        public class SerializableSample : global::java.util.ArrayList
        {

            public int Number;

        }

        public enum EnumSample
        {

            One,

        }

        public delegate void DelegateSample();

        public class AttributeSample : Attribute
        {

        }

        /// <summary>
        /// An interface that proxies implement.
        /// </summary>
        public interface InterfaceSample
        {

            /// <summary>
            /// Gets the answer of the proxy.
            /// </summary>
            /// <returns>A number.</returns>
            int GetNumber();

        }

        /// <summary>
        /// Gives the same answer to every call of a proxy.
        /// </summary>
        class SampleInvocationHandler : global::java.lang.reflect.InvocationHandler
        {

            /// <summary>
            /// The answer to every call.
            /// </summary>
            public object Result;

            /// <summary>
            /// The number of calls so far.
            /// </summary>
            public int Calls;

            /// <inheritdoc />
            public object invoke(object proxy, global::java.lang.reflect.Method method, object[] args)
            {
                Calls++;
                return Result;
            }

        }

        /// <summary>
        /// Reads objects whose classes are in the specified assembly or in the class library.
        /// </summary>
        class SampleInputStream : global::java.io.ObjectInputStream
        {

            readonly Assembly assembly;

            public SampleInputStream(byte[] buffer, Assembly assembly) :
                base(new global::java.io.ByteArrayInputStream(buffer))
            {
                this.assembly = assembly;
            }

            protected override global::java.lang.Class resolveClass(global::java.io.ObjectStreamClass desc)
            {
                return global::java.lang.Class.forName(desc.getName(), false, global::ikvm.runtime.AssemblyClassLoader.getAssemblyClassLoader(assembly));
            }

        }

        /// <summary>
        /// Gives the finalizer thread its Java thread, which holds on to the assemblies of the code that needed it first.
        /// </summary>
        class JavaThreadUser
        {

            ~JavaThreadUser() => global::java.lang.Thread.currentThread();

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

        /// <summary>
        /// Makes an assembly that can be unloaded.
        /// </summary>
        /// <param name="name">Its name.</param>
        /// <returns>Its module.</returns>
        static ModuleBuilder DefineCollectibleModule(string name)
        {
            return AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.RunAndCollect).DefineDynamicModule(name);
        }

        /// <summary>
        /// Calls a method of a class by reflection. The class and its base class are in assemblies of their own.
        /// </summary>
        /// <returns>A reference to the class.</returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference InvokeMethodOfDerivedClass()
        {
            // the assembly that refers to the other one is the older one, as it is with the classes of two class loaders
            var m = DefineCollectibleModule("Derived");
            var b = DefineCollectibleModule("Base").DefineType("Base", TypeAttributes.Public).CreateType();
            var d = m.DefineType("Derived", TypeAttributes.Public, b);
            var g = d.DefineMethod("GetNumber", MethodAttributes.Public | MethodAttributes.Static, typeof(int), Type.EmptyTypes).GetILGenerator();
            g.Emit(OpCodes.Ldc_I4_5);
            g.Emit(OpCodes.Ret);

            var c = GetClass(d.CreateType());
            c.getSuperclass().Should().BeSameAs(GetClass(b));
            c.getMethod("GetNumber").invoke(null).Should().Be(global::java.lang.Integer.valueOf(5));
            return new WeakReference(c);
        }

        /// <summary>
        /// The CLR can crash after two assemblies went away together, if the one that refers to the other owns a dynamic method.
        /// </summary>
        [TestMethod]
        public void AssembliesThatReferToEachOtherCanBeUnloadedTogether()
        {
            for (int n = 0; n < 5; n++)
                ShouldBeUnloaded(InvokeMethodOfDerivedClass());
        }

        static byte[] Write(object o)
        {
            var b = new global::java.io.ByteArrayOutputStream();
            using (var s = new global::java.io.ObjectOutputStream(b))
                s.writeObject(o);

            return b.toByteArray();
        }

        static object CreateSerializableSample(Assembly assembly)
        {
            var o = Activator.CreateInstance(assembly.GetType(typeof(SerializableSample).FullName, true));
            o.GetType().GetField(nameof(SerializableSample.Number)).SetValue(o, 5);
            return o;
        }

        [TestMethod]
        public void AssemblyCanBeUnloadedAfterBeanInfoOfItsTypesWasRead()
        {
            ShouldBeUnloaded(UseAndUnload(type =>
            {
                var i = global::java.beans.Introspector.getBeanInfo(GetClass(type));
                i.getBeanDescriptor().getBeanClass().Should().BeSameAs(GetClass(type));
                i.getMethodDescriptors().Select(m => m.getName()).Should().Contain(nameof(Sample.GetSamples));
            }));
        }

        [TestMethod]
        public void AssemblyCanBeUnloadedAfterItsTypesWereSerialized()
        {
            ShouldBeUnloaded(UseAndUnload(type =>
            {
                var o = CreateSerializableSample(type.Assembly);
                using var s = new SampleInputStream(Write(o), type.Assembly);
                var c = s.readObject();
                c.GetType().Should().BeSameAs(o.GetType());
                c.GetType().GetField(nameof(SerializableSample.Number)).GetValue(c).Should().Be(5);
            }));
        }

        /// <summary>
        /// What the call in <see cref="Invoke"/> remembers.
        /// </summary>
        static InvokeCache<MH<global::java.lang.invoke.MethodHandle, object, object>> invokeCache;

        /// <summary>
        /// Does what a call of <see cref="global::java.lang.invoke.MethodHandle"/>.invoke is compiled into.
        /// </summary>
        static object Invoke(global::java.lang.invoke.MethodHandle handle, object arg)
        {
            return ByteCodeHelper.GetDelegateForInvoke<MH<global::java.lang.invoke.MethodHandle, object, object>>(handle, null, ref invokeCache)(handle, arg);
        }

        /// <summary>
        /// Every such call remembers what it needs for the first type of a method handle it has seen.
        /// </summary>
        [TestMethod]
        public void AssemblyCanBeUnloadedAfterMethodHandlesWithItsTypesWereInvoked()
        {
            for (int n = 0; n < 2; n++)
            {
                ShouldBeUnloaded(UseAndUnload(type =>
                {
                    var a = Array.CreateInstance(type, 1);
                    var o = Activator.CreateInstance(type);
                    var fixedArity = global::java.lang.invoke.MethodHandles.identity(GetClass(a.GetType()));
                    var variableArity = fixedArity.asVarargsCollector(GetClass(a.GetType()));

                    // the second time, the call knows the type
                    for (int i = 0; i < 2; i++)
                    {
                        Invoke(fixedArity, a).Should().BeSameAs(a);
                        Invoke(variableArity, o).Should().BeAssignableTo<Array>().Which.GetValue(0).Should().BeSameAs(o);
                        Invoke(global::java.lang.invoke.MethodHandles.identity(GetClass(type)), o).Should().BeSameAs(o);
                    }
                }));
            }
        }

        /// <summary>
        /// The class of a proxy is compiled at run time, and refers to the assembly of the interface.
        /// </summary>
        [TestMethod]
        public void AssemblyCanBeUnloadedAfterItsInterfaceWasImplementedByProxy()
        {
            Unloading.SkipIfNotSupported();

            ShouldBeUnloaded(UseAndUnload(type =>
            {
                var t = type.Assembly.GetType(typeof(InterfaceSample).FullName, true);
                var h = new SampleInvocationHandler() { Result = global::java.lang.Integer.valueOf(5) };
                var p = global::java.lang.reflect.Proxy.newProxyInstance(GetClass(t).getClassLoader(), [GetClass(t)], h);
                t.GetMethod(nameof(InterfaceSample.GetNumber)).Invoke(p, null).Should().Be(5);
                h.Calls.Should().Be(1);
            }));
        }

        /// <summary>
        /// The class of such a proxy only has to do with the assembly because of its class loader.
        /// </summary>
        [TestMethod]
        public void AssemblyCanBeUnloadedAfterItsClassLoaderHadProxy()
        {
            Unloading.SkipIfNotSupported();

            ShouldBeUnloaded(UseAndUnload(type =>
            {
                var h = new SampleInvocationHandler();
                var p = (global::java.lang.Runnable)global::java.lang.reflect.Proxy.newProxyInstance(GetClass(type).getClassLoader(), [typeof(global::java.lang.Runnable)], h);
                p.run();
                h.Calls.Should().Be(1);
            }));
        }

        [TestMethod]
        public void ReferencesToClassesStayAsLongAsTheAssembly()
        {
            var queue = new global::java.lang.@ref.ReferenceQueue();
            var references = new List<global::java.lang.@ref.Reference>();

            ShouldBeUnloaded(UseAndUnload(type =>
            {
                var l = global::ikvm.runtime.AssemblyClassLoader.getAssemblyClassLoader(type.Assembly);
                var prefix = "cli." + typeof(CollectibleAssemblyTests).FullName + "$";
                var classes = new Func<global::java.lang.Class>[]
                {
                    () => GetClass(type),
                    () => GetClass(type.MakeArrayType()),
                    () => GetClass(typeof(List<>).MakeGenericType(type)),
                    () => GetClass(typeof(List<>).MakeGenericType(type).MakeArrayType()),
                    () => global::java.lang.Class.forName(prefix + nameof(EnumSample) + "$__Enum", true, l),
                    () => global::java.lang.Class.forName(prefix + nameof(DelegateSample) + "$Method", true, l),
                    () => global::java.lang.Class.forName(prefix + nameof(AttributeSample) + "$Annotation", true, l),
                };

                foreach (var c in classes)
                {
                    references.Add(new global::java.lang.@ref.WeakReference(c(), queue));
                    references.Add(new global::java.lang.@ref.SoftReference(c(), queue));
                    references.Add(new global::java.lang.@ref.PhantomReference(c(), queue));
                }

                // a class is in use as long as its assembly, even if nothing else refers to it
                for (int n = 0; n < 5; n++)
                    Collect();

                queue.poll().Should().BeNull();
                for (int i = 0; i < references.Count; i++)
                    if (references[i] is not global::java.lang.@ref.PhantomReference)
                        references[i].get().Should().NotBeNull().And.BeSameAs(classes[i / 3]());
            }));

            var queued = new HashSet<object>();
            for (int n = 0; n < 20 && queued.Count < references.Count; n++)
            {
                Collect();
                while (queue.poll() is object r)
                    queued.Add(r);
            }

            references.Should().AllSatisfy(r => r.get().Should().BeNull());
            queued.SetEquals(references).Should().BeTrue();
        }

        [TestMethod]
        public void FinalizersCanUseTheClassCachesWhileTheAssemblyIsUnloaded()
        {
            new Action(() => new JavaThreadUser())();
            Collect();

            var weak = (global::java.lang.@ref.WeakReference)null;
            var results = new List<object>();

            ShouldBeUnloaded(UseAndUnload(type =>
            {
                var t = type.Assembly.GetType(typeof(FinalizedSample).FullName, true);
                var o = Activator.CreateInstance(t);

                object[] UseCaches() => new object[]
                {
                    global::java.beans.Introspector.getBeanInfo(GetClass(t)).getMethodDescriptors().Length,
                    Write(CreateSerializableSample(type.Assembly)).Length,
                    new global::java.lang.@ref.WeakReference(GetClass(t)).get() == GetClass(t),
                };

                var expected = UseCaches();
                weak = new global::java.lang.@ref.WeakReference(GetClass(t));

                t.GetField(nameof(FinalizedSample.Instance)).SetValue(null, o);
                t.GetField(nameof(FinalizedSample.Finalizing)).SetValue(o, new Action<object>(self =>
                {
                    try
                    {
                        results.Add(UseCaches().SequenceEqual(expected));

                        // the second time, the finalizers of everything that is unloaded with it have run
                        if (results.Count == 1)
                            GC.ReRegisterForFinalize(self);
                    }
                    catch (Exception e)
                    {
                        results.Add(e.ToString());
                    }
                }));
            }));

            results.Should().Equal(true, true);
            weak.get().Should().BeNull();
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

        /// <summary>
        /// A finalizer that runs while the assembly is unloaded can call a proxy for one of its interfaces, and make another one.
        /// </summary>
        [TestMethod]
        public void FinalizersCanUseProxiesWhileTheAssemblyIsUnloaded()
        {
            Unloading.SkipIfNotSupported();

            new Action(() => new JavaThreadUser())();
            Collect();

            var results = new List<object>();

            ShouldBeUnloaded(UseAndUnload(type =>
            {
                var t = type.Assembly.GetType(typeof(FinalizedSample).FullName, true);
                var i = type.Assembly.GetType(typeof(InterfaceSample).FullName, true);
                var h = new SampleInvocationHandler() { Result = global::java.lang.Integer.valueOf(5) };
                object CreateProxy() => global::java.lang.reflect.Proxy.newProxyInstance(GetClass(t).getClassLoader(), [GetClass(i)], h);
                object Call(object proxy) => i.GetMethod(nameof(InterfaceSample.GetNumber)).Invoke(proxy, null);
                var p = CreateProxy();
                Call(p).Should().Be(5);
                var o = Activator.CreateInstance(t);

                t.GetField(nameof(FinalizedSample.Instance)).SetValue(null, o);
                t.GetField(nameof(FinalizedSample.Finalizing)).SetValue(o, new Action<object>(self =>
                {
                    try
                    {
                        // Java only has weak references to the class of the old proxy, so the new one gets another
                        results.Add(Call(p));
                        results.Add(Call(CreateProxy()));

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

            results.Should().Equal(5, 5, 5, 5);
        }

#endif

    }

}
