using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
#if NET
using System.Runtime.Loader;
#endif

using FluentAssertions;

using IKVM.Runtime;
using IKVM.Runtime.Vfs;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime.Vfs
{

    [TestClass]
    public class VfsAssemblyDirectoryTests
    {

        [TestMethod]
        public void CanGetAssemblyDirectory()
        {
            var dir = new VfsAssemblyDirectory(JVM.Vfs.Context);
            var asm = typeof(VfsAssemblyDirectoryTests).Assembly.GetName();
            var ent = dir.GetEntry($"{asm.Name}__{asm.Version}__{BitConverter.ToString(asm.GetPublicKeyToken()).ToLower().Replace("-", "")}") as VfsDirectory;
            ent.Should().NotBeNull();
            ent.List().Should().HaveCount(2);
            ent.GetEntry("classes").Should().BeAssignableTo<VfsDirectory>();
            ent.GetEntry("resources").Should().BeAssignableTo<VfsDirectory>();
        }

        [TestMethod]
        public void CanGetAssemblyResource()
        {
            var dir = new VfsAssemblyDirectory(JVM.Vfs.Context);
            var asm = typeof(VfsAssemblyDirectoryTests).Assembly.GetName();
            var ent = dir.GetEntry($"{asm.Name}__{asm.Version}__{BitConverter.ToString(asm.GetPublicKeyToken()).ToLower().Replace("-", "")}") as VfsDirectory;
            ent.Should().NotBeNull();
            ent.List().Should().HaveCount(2);
            var res = ent.GetEntry("resources") as VfsDirectory;
            res.Should().NotBeNull();
            var rsx = res.GetEntry("IKVM.Tests.Runtime.Vfs.VfsTestResource.txt") as VfsFile;
            rsx.Should().NotBeNull();
            new StreamReader(rsx.Open(FileMode.Open, FileAccess.Read)).ReadLine().Should().Be("TEST");
        }

        [TestMethod]
        public void CanFindClassFileInPackage()
        {
            var dir = new VfsAssemblyClassDirectory(JVM.Vfs.Context, typeof(global::java.lang.Object).Assembly, "java.lang");
            var ent = dir.GetEntry("Object.class");
            ent.Should().NotBeNull();
            ent.Should().BeOfType<VfsAssemblyClassFile>();
            new BinaryReader(((VfsFile)ent).Open(FileMode.Open, FileAccess.Read)).ReadUInt32().Should().Be(0xBEBAFECA);
        }

        [TestMethod]
        public void CanFindClassFileForNestedClass()
        {
            var dir = new VfsAssemblyClassDirectory(JVM.Vfs.Context, typeof(global::java.lang.Character).Assembly, "java.lang");
            var ent = dir.GetEntry("Character$Subset.class");
            ent.Should().NotBeNull();
            ent.Should().BeOfType<VfsAssemblyClassFile>();
            new BinaryReader(((VfsFile)ent).Open(FileMode.Open, FileAccess.Read)).ReadUInt32().Should().Be(0xBEBAFECA);
        }

        [TestMethod]
        public void CanFindClassFileForAnonymousClass()
        {
            var dir = new VfsAssemblyClassDirectory(JVM.Vfs.Context, typeof(global::java.lang.ClassLoader).Assembly, "java.lang");
            var ent = dir.GetEntry("ClassLoader$1.class");
            ent.Should().NotBeNull();
            ent.Should().BeOfType<VfsAssemblyClassFile>();
            new BinaryReader(((VfsFile)ent).Open(FileMode.Open, FileAccess.Read)).ReadUInt32().Should().Be(0xBEBAFECA);
        }

        [TestMethod]
        public void CanFindClassFileForInnerClassOfInterface()
        {
            var dir = new VfsAssemblyClassDirectory(JVM.Vfs.Context, typeof(global::java.lang.CharSequence).Assembly, "java.lang");
            var ent = dir.GetEntry("CharSequence$1CharIterator.class");
            ent.Should().NotBeNull();
            ent.Should().BeOfType<VfsAssemblyClassFile>();
            new BinaryReader(((VfsFile)ent).Open(FileMode.Open, FileAccess.Read)).ReadUInt32().Should().Be(0xBEBAFECA);
        }

        [TestMethod]
        public void CanFindClassFileForNestedClassOfInterface()
        {
            var dir = new VfsAssemblyClassDirectory(JVM.Vfs.Context, typeof(global::javax.tools.JavaFileObject).Assembly, "javax.tools");
            var ent = dir.GetEntry("JavaFileObject$Kind.class");
            ent.Should().NotBeNull();
            ent.Should().BeOfType<VfsAssemblyClassFile>();
            new BinaryReader(((VfsFile)ent).Open(FileMode.Open, FileAccess.Read)).ReadUInt32().Should().Be(0xBEBAFECA);
        }

        /// <summary>
        /// An application can load an assembly from memory again after it has changed. On .NET Framework, both are in the same place and have the same name.
        /// </summary>
        [TestMethod]
        public void FindsEachAssemblyOfTheSameName()
        {
            var first = LoadCopy();
            var second = LoadCopy();
            second.FullName.Should().Be(first.FullName);
            second.ManifestModule.ModuleVersionId.Should().NotBe(first.ManifestModule.ModuleVersionId);

            foreach (var assembly in new[] { first, second })
                JVM.Vfs.GetEntry(VfsTable.GetAssemblyClassesPath(JVM.Vfs.Context, assembly, JVM.Properties.HomePath)).Should().BeAssignableTo<VfsDirectory>();
        }

        /// <summary>
        /// Loads a copy of this assembly from memory, which has an MVID of its own.
        /// </summary>
        /// <returns>The copy.</returns>
        static Assembly LoadCopy()
        {
            var assembly = typeof(VfsAssemblyDirectoryTests).Assembly;
            var image = File.ReadAllBytes(assembly.Location);
            var mvid = assembly.ManifestModule.ModuleVersionId.ToByteArray();
            var position = image.AsSpan().IndexOf(mvid);
            Guid.NewGuid().ToByteArray().CopyTo(image, position);
            return Assembly.Load(image);
        }

        /// <summary>
        /// There can be a dynamic assembly for each class loader. .NET asks the handlers of the application for each one that is loaded by its name.
        /// </summary>
        [TestMethod]
        public void SearchByMvidDoesNotLoadDynamicAssembliesByName()
        {
            var name = "IKVM.Tests.VfsAssemblyDirectoryTests." + Guid.NewGuid().ToString("N");
            AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run);

            var asked = new ConcurrentBag<string>();
            ResolveEventHandler handler = (_, args) =>
            {
                asked.Add(new AssemblyName(args.Name).Name);
                return null;
            };

            AppDomain.CurrentDomain.AssemblyResolve += handler;

            try
            {
                JVM.Vfs.Context.GetAssembly(Guid.NewGuid()).Should().BeNull();
            }
            finally
            {
                AppDomain.CurrentDomain.AssemblyResolve -= handler;
            }

            asked.Should().NotContain(name);
        }

#if NETFRAMEWORK

        /// <summary>
        /// An application can write an assembly with Reflection.Emit and load it. The builder stays in the process, and has the same name.
        /// </summary>
        [TestMethod]
        public void FindsAssemblyNextToItsBuilder()
        {
            var name = "IKVM.Tests." + Guid.NewGuid().ToString("N");
            var builder = AppDomain.CurrentDomain.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.RunAndSave, Path.GetTempPath());
            builder.DefineDynamicModule(name, name + ".dll");
            builder.Save(name + ".dll");

            var assembly = Assembly.LoadFrom(Path.Combine(Path.GetTempPath(), name + ".dll"));
            JVM.Vfs.GetEntry(VfsTable.GetAssemblyClassesPath(JVM.Vfs.Context, assembly, JVM.Properties.HomePath)).Should().BeAssignableTo<VfsDirectory>();
        }

#endif

        /// <summary>
        /// A search can go through all assemblies of the process, so the directory remembers what it has found.
        /// </summary>
        /// <param name="byMvid">Whether the directory has the MVID of the assembly as its name instead of the full name.</param>
        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void SearchesOnlyOnceForEachAssembly(bool byMvid)
        {
            var context = new CountingVfsContext();
            var directory = new VfsAssemblyDirectory(context);
            var assembly = typeof(VfsAssemblyDirectoryTests).Assembly;
            var name = byMvid ? assembly.ManifestModule.ModuleVersionId.ToString("N") : VfsTable.GetAssemblyDirectoryName(JVM.Vfs.Context, assembly);

            var entry = directory.GetEntry(name);
            entry.Should().BeAssignableTo<VfsDirectory>();
            var searches = context.Searches;
            searches.Should().BeGreaterThan(0);

            directory.GetEntry(name).Should().BeSameAs(entry);
            context.Searches.Should().Be(searches);
        }

        /// <summary>
        /// Provides the assemblies of the runtime, and counts how often it is asked for one.
        /// </summary>
        sealed class CountingVfsContext : VfsContext
        {

            /// <summary>
            /// Gets the number of searches so far.
            /// </summary>
            public int Searches { get; private set; }

            /// <inheritdoc />
            public override RuntimeContext Context => JVM.Vfs.Context.Context;

            /// <inheritdoc />
            public override Assembly GetAssembly(AssemblyName name)
            {
                Searches++;
                return JVM.Vfs.Context.GetAssembly(name);
            }

            /// <inheritdoc />
            public override Assembly GetAssembly(Guid mvid)
            {
                Searches++;
                return JVM.Vfs.Context.GetAssembly(mvid);
            }

        }

        [TestMethod]
        public void KeepsDirectoryAsLongAsAssemblyIsLoaded()
        {
            var directory = new VfsAssemblyDirectory(JVM.Vfs.Context);
            var entry = GetWeakEntry(directory, VfsTable.GetAssemblyDirectoryName(JVM.Vfs.Context, typeof(VfsAssemblyDirectoryTests).Assembly));

            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();

            entry.IsAlive.Should().BeTrue();
            GC.KeepAlive(directory);
        }

        /// <summary>
        /// Gets a weak reference to an entry. This is a method of its own so that no local variable refers to the entry once it returns.
        /// </summary>
        /// <param name="directory"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static WeakReference GetWeakEntry(VfsDirectory directory, string name)
        {
            return new WeakReference(directory.GetEntry(name));
        }

#if NET

        /// <summary>
        /// A handler of the application can give the runtime an assembly of another load context for a name. After a plugin was loaded again, that can be a newer
        /// one, although the old one still exists.
        /// </summary>
        [TestMethod]
        public void SearchesAgainForAssemblyOfOtherLoadContext()
        {
            var location = typeof(VfsAssemblyDirectoryTests).Assembly.Location;
            var first = new AssemblyLoadContext("First", isCollectible: true).LoadFromAssemblyPath(location);
            var second = new AssemblyLoadContext("Second", isCollectible: true).LoadFromAssemblyPath(location);

            var context = new HandlerVfsContext() { Assembly = first };
            var directory = new VfsAssemblyDirectory(context);
            var name = VfsTable.GetAssemblyDirectoryName(context, first);
            var entry = directory.GetEntry(name);
            entry.Should().BeAssignableTo<VfsDirectory>();
            directory.GetEntry(name).Should().BeSameAs(entry);

            context.Assembly = second;
            directory.GetEntry(name).Should().BeAssignableTo<VfsDirectory>().And.NotBeSameAs(entry);

            context.Assembly = first;
            directory.GetEntry(name).Should().BeSameAs(entry);
        }

        /// <summary>
        /// Provides what a handler of the application gives the runtime for a name.
        /// </summary>
        sealed class HandlerVfsContext : VfsContext
        {

            /// <summary>
            /// Gets or sets the assembly that the handler gives.
            /// </summary>
            public Assembly Assembly { get; set; }

            /// <inheritdoc />
            public override RuntimeContext Context => JVM.Vfs.Context.Context;

            /// <inheritdoc />
            public override Assembly GetAssembly(AssemblyName name) => Assembly;

            /// <inheritdoc />
            public override Assembly GetAssembly(Guid mvid) => null;

            /// <inheritdoc />
            public override bool IsFixed(Assembly assembly) => JVM.Vfs.Context.IsFixed(assembly);

        }

        [TestMethod]
        public void DoesNotKeepAssemblyFromBeingUnloaded()
        {
            // the same assembly in two load contexts, of which only one is unloaded
            var (unloadedDirectory, unloadedContext) = UseAssemblyAndUnload();
            var otherContext = new AssemblyLoadContext("Other", isCollectible: true);
            var otherDirectory = LoadAssembly(otherContext);
            UseAssembly(otherDirectory);

            for (var i = 0; i < 20 && unloadedContext.IsAlive; i++)
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
            }

            unloadedContext.IsAlive.Should().BeFalse();
            unloadedDirectory.GetEntry(LoadedAssemblyDirectoryName).Should().BeNull();
            UseAssembly(otherDirectory);
            GC.KeepAlive(otherContext);
        }

        /// <summary>
        /// Uses the directory of this assembly in a load context that is unloaded at the end. This is a method of its own so that no local variable refers to
        /// the load context once it returns.
        /// </summary>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static (VfsDirectory Directory, WeakReference LoadContext) UseAssemblyAndUnload()
        {
            var loadContext = new AssemblyLoadContext("Unloaded", isCollectible: true);
            var directory = LoadAssembly(loadContext);
            UseAssembly(directory);
            loadContext.Unload();
            return (directory, new WeakReference(loadContext, trackResurrection: true));
        }

        /// <summary>
        /// Gets the name of the directory that belongs to this assembly when it was loaded by <see cref="LoadAssembly"/>.
        /// </summary>
        static string LoadedAssemblyDirectoryName => typeof(VfsAssemblyDirectoryTests).Assembly.ManifestModule.ModuleVersionId.ToString("N");

        /// <summary>
        /// Loads this assembly into the load context, and gets a directory for the assemblies of that load context.
        /// </summary>
        /// <param name="loadContext"></param>
        /// <returns></returns>
        static VfsDirectory LoadAssembly(AssemblyLoadContext loadContext)
        {
            loadContext.LoadFromStream(new MemoryStream(File.ReadAllBytes(typeof(VfsAssemblyDirectoryTests).Assembly.Location)));
            return new VfsAssemblyDirectory(new LoadContextVfsContext(loadContext));
        }

        /// <summary>
        /// Lists the classes and reads a resource of the assembly that was loaded by <see cref="LoadAssembly"/>.
        /// </summary>
        /// <param name="directory"></param>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static void UseAssembly(VfsDirectory directory)
        {
            var assembly = directory.GetEntry(LoadedAssemblyDirectoryName).Should().BeAssignableTo<VfsDirectory>().Subject;

            var package = (VfsDirectory)assembly.GetEntry("classes");
            foreach (var name in new[] { "cli", "IKVM", "Tests", "Runtime", "Vfs" })
                package = package.GetEntry(name).Should().BeAssignableTo<VfsDirectory>().Subject;
            package.List().Should().Contain("VfsAssemblyDirectoryTests.class");

            var resource = ((VfsDirectory)assembly.GetEntry("resources")).GetEntry("IKVM.Tests.Runtime.Vfs.VfsTestResource.txt").Should().BeAssignableTo<VfsFile>().Subject;
            using var reader = new StreamReader(resource.Open(FileMode.Open, FileAccess.Read));
            reader.ReadLine().Should().Be("TEST");
        }

        /// <summary>
        /// Provides the assemblies of a load context to the VFS, as the context of the runtime does for the load context that IKVM is in.
        /// </summary>
        sealed class LoadContextVfsContext : VfsContext
        {

            readonly WeakReference<AssemblyLoadContext> loadContext;

            /// <summary>
            /// Initializes a new instance.
            /// </summary>
            /// <param name="loadContext"></param>
            public LoadContextVfsContext(AssemblyLoadContext loadContext)
            {
                this.loadContext = new WeakReference<AssemblyLoadContext>(loadContext);
            }

            /// <inheritdoc />
            public override RuntimeContext Context => JVM.Vfs.Context.Context;

            /// <inheritdoc />
            public override Assembly GetAssembly(Guid mvid) => GetAssemblies().FirstOrDefault(i => i.ManifestModule.ModuleVersionId == mvid);

            /// <inheritdoc />
            public override Assembly GetAssembly(AssemblyName name) => GetAssemblies().FirstOrDefault(i => i.GetName().Name == name.Name);

            IEnumerable<Assembly> GetAssemblies() => loadContext.TryGetTarget(out var target) ? target.Assemblies : [];

        }

#endif

    }

}
