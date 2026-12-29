using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Threading;
using System.Threading.Tasks;

using FluentAssertions;

using IKVM.Runtime;
using IKVM.Runtime.Vfs;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime.Vfs
{

    [TestClass]
    public class VfsAssemblyClassDirectoryTests
    {

        /// <summary>
        /// Gets a new directory for the root package of the assembly, so one that has not looked at any type yet.
        /// </summary>
        /// <param name="assembly"></param>
        /// <returns></returns>
        static VfsDirectory GetRoot(Assembly assembly)
        {
            return new VfsAssemblyClassDirectory(JVM.Vfs.Context, assembly, "");
        }

        /// <summary>
        /// Gets a new directory for the root package of the Java class library.
        /// </summary>
        /// <returns></returns>
        static VfsDirectory GetJavaRoot()
        {
            return GetRoot(typeof(global::java.lang.Object).Assembly);
        }

        /// <summary>
        /// Looks up one name after the other. Returns <c>null</c> if one of them does not exist.
        /// </summary>
        /// <param name="directory"></param>
        /// <param name="path"></param>
        /// <returns></returns>
        static VfsDirectory GetPackage(VfsDirectory directory, string path)
        {
            foreach (var name in path.Split('/'))
                directory = (VfsDirectory)directory?.GetEntry(name);

            return directory;
        }

        [TestMethod]
        public void CanListPackage()
        {
            var list = GetPackage(GetJavaRoot(), "java/lang").List();
            list.Should().Contain(["Object.class", "String.class", "Character$Subset.class", "ClassLoader$1.class", "reflect"]);
            list.Should().NotContain(["", "lang", "Method.class", "reflect.class"]);
            list.Should().OnlyHaveUniqueItems();
        }

        [TestMethod]
        public void CanListPackageThatContainsOnlyPackages()
        {
            var list = GetPackage(GetJavaRoot(), "java").List();
            list.Should().Contain(["lang", "util"]);
            list.Should().NotContain(i => i.EndsWith(".class"));
            list.Should().OnlyHaveUniqueItems();
        }

        [TestMethod]
        public void CanListRootPackage()
        {
            var list = GetJavaRoot().List();
            list.Should().Contain(["java", "javax", "sun"]);
            list.Should().OnlyHaveUniqueItems();
        }

        [TestMethod]
        [DataRow("nope")]
        [DataRow("jav")]
        [DataRow("java/lan")]
        [DataRow("java/lang/nope")]
        [DataRow("java/lang/Object")]
        [DataRow("java/lang/reflect/lang")]
        public void DoesNotFindPackageThatDoesNotExist(string path)
        {
            GetPackage(GetJavaRoot(), path).Should().BeNull();

            // the same once all types are known
            var root = GetJavaRoot();
            root.List();
            GetPackage(root, path).Should().BeNull();
        }

        [TestMethod]
        public void ListOfPackageThatDoesNotExistIsEmpty()
        {
            new VfsAssemblyClassDirectory(JVM.Vfs.Context, typeof(global::java.lang.Object).Assembly, "java.nope").List().Should().BeEmpty();
        }

        [TestMethod]
        public void FindsEveryPackageThatIsListed()
        {
            var root = GetJavaRoot();
            var todo = new Queue<VfsDirectory>([root]);
            var packages = 0;
            var classes = 0;

            while (todo.Count > 0)
            {
                foreach (var name in todo.Peek().List())
                {
                    if (name.EndsWith(".class"))
                    {
                        classes++;
                        continue;
                    }

                    var package = todo.Peek().GetEntry(name).Should().BeOfType<VfsAssemblyClassDirectory>("{0} is listed", name).Subject;
                    package.List().Should().NotBeEmpty("{0} is listed", name);
                    todo.Enqueue(package);
                    packages++;
                }

                todo.Dequeue();
            }

            packages.Should().BeGreaterThan(1000);
            classes.Should().BeGreaterThan(20000);
        }

        [TestMethod]
        public void ListsTheSameAfterLookups()
        {
            var root = GetJavaRoot();
            GetPackage(root, "sun/misc").Should().NotBeNull();
            GetPackage(root, "java/lang").Should().NotBeNull();
            GetPackage(root, "nope").Should().BeNull();
            root.List().Should().Equal(GetJavaRoot().List());
            GetPackage(root, "java/lang").List().Should().Equal(GetPackage(GetJavaRoot(), "java/lang").List());
        }

        [TestMethod]
        public void ListIsNotAffectedByChangesToEarlierList()
        {
            var package = GetPackage(GetJavaRoot(), "java/lang");
            var list = package.List();
            var copy = list.ToArray();
            Array.Clear(list, 0, list.Length);
            package.List().Should().Equal(copy);
        }

        [TestMethod]
        public void DoesNotListAnnotationProxies()
        {
            var list = GetPackage(GetJavaRoot(), "java/lang/annotation").List();
            list.Should().Contain("Retention.class");
            list.Should().NotContain(i => i.Contains("$Proxy"));
        }

        [TestMethod]
        public void ListsManagedTypesUnderTheirJavaNames()
        {
            var root = GetRoot(typeof(object).Assembly);
            root.List().Should().Equal("cli");
            GetPackage(root, "cli/System").List().Should().Contain(["Object.class", "Environment$SpecialFolder.class", "Collections"]);
            GetPackage(root, "cli/System/Collections/Generic").List().Should().Contain("List$$00601.class");
            GetPackage(root, "System").Should().BeNull();
        }

        [TestMethod]
        public void ListsOtherTypesWhenOneCannotBeLoaded()
        {
            var assembly = CreateAssembly(GetUniqueAssemblyName(), ("A", "First", false), ("A.B", "Second", false), ("C", "Broken", true), ("D", "Last", false));
            assembly.Invoking(a => a.GetTypes()).Should().Throw<ReflectionTypeLoadException>().Which.Types.Should().Contain(i => i == null);

            var root = GetRoot(assembly);
            GetPackage(root, "cli/C").Should().BeNull();
            GetPackage(root, "cli/D").Should().NotBeNull();
            GetPackage(root, "cli").List().Should().Equal("A", "D");
            GetPackage(root, "cli/A").List().Should().Equal("First.class", "B");
            GetPackage(root, "cli/A/B").List().Should().Equal("Second.class");
            GetPackage(root, "cli/D").List().Should().Equal("Last.class");
        }

        [TestMethod]
        public void FindsTypeThatCanBeLoadedLater()
        {
            var assemblyName = GetUniqueAssemblyName();
            var assembly = CreateAssembly(assemblyName, ("A", "First", false), ("C", "Broken", true), ("D", "Last", false));

            var listed = GetRoot(assembly);
            GetPackage(listed, "cli").List().Should().Equal("A", "D");
            var searched = GetRoot(assembly);
            GetPackage(searched, "cli/C").Should().BeNull();

            // from here on the assembly with the base class can be found
            var missing = CreateAssembly(assemblyName + ".Missing", ("Missing", "Base", false));
            ResolveEventHandler resolve = (_, e) => new AssemblyName(e.Name).Name == assemblyName + ".Missing" ? missing : null;
            AppDomain.CurrentDomain.AssemblyResolve += resolve;

            try
            {
                GetPackage(listed, "cli").List().Should().Equal("A", "C", "D");
                GetPackage(searched, "cli/C").Should().NotBeNull();
                GetPackage(searched, "cli/C").List().Should().Equal("Broken.class");
            }
            finally
            {
                AppDomain.CurrentDomain.AssemblyResolve -= resolve;
            }
        }

        [TestMethod]
        public async Task CanBeUsedByManyThreadsAtOnce()
        {
            var root = GetJavaRoot();
            using var barrier = new Barrier(8);

            var lists = await Task.WhenAll(Enumerable.Range(0, barrier.ParticipantCount).Select(i => Task.Factory.StartNew(() =>
            {
                barrier.SignalAndWait();
                GetPackage(root, i % 2 == 0 ? "nope" : "java/nope").Should().BeNull();
                return GetPackage(root, "java/lang").List();
            }, TaskCreationOptions.LongRunning)));

            var expected = GetPackage(GetJavaRoot(), "java/lang").List();
            foreach (var list in lists)
                list.Should().Equal(expected);
        }

#if NET

        // these measure what is allocated, because to go through all types of the class library allocates megabytes

        [TestMethod]
        public void GoesThroughTypesOnlyOnce()
        {
            var root = GetJavaRoot();
            root.List();

            var start = GC.GetAllocatedBytesForCurrentThread();
            GetPackage(root, "java/awt/dnd/peer").List();
            GetPackage(root, "java/nope");
            GetPackage(root, "nope");

            // normally this takes a few kilobytes, but when hot reload is possible, the index looks for new types each time
            (GC.GetAllocatedBytesForCurrentThread() - start).Should().BeLessThan(5_000_000);
        }

        [TestMethod]
        public void GoesThroughNoMoreTypesThanLookupNeeds()
        {
            // loading the types is not what this is about
            typeof(global::java.lang.Object).Assembly.GetTypes();

            // the class library starts with java.lang.Object
            var start = GC.GetAllocatedBytesForCurrentThread();
            GetPackage(GetJavaRoot(), "java/lang").Should().NotBeNull();
            (GC.GetAllocatedBytesForCurrentThread() - start).Should().BeLessThan(1_000_000);
        }

#endif

        /// <summary>
        /// Gets a name for an assembly that no other test uses.
        /// </summary>
        /// <returns></returns>
        static string GetUniqueAssemblyName()
        {
            return "IKVM.Tests.VfsAssemblyClassDirectoryTests." + Guid.NewGuid().ToString("N");
        }

        /// <summary>
        /// Creates and loads an assembly with the given types. The ones marked as broken cannot be loaded, because their base class Missing.Base is in an
        /// assembly that does not exist: its name is that of this assembly followed by ".Missing".
        /// </summary>
        /// <param name="assemblyName"></param>
        /// <param name="types"></param>
        /// <returns></returns>
        static Assembly CreateAssembly(string assemblyName, params (string Namespace, string Name, bool Broken)[] types)
        {
            var metadata = new MetadataBuilder();
            metadata.AddModule(0, metadata.GetOrAddString(assemblyName + ".dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
            metadata.AddAssembly(metadata.GetOrAddString(assemblyName), new Version(1, 0, 0, 0), default, default, default, default);

            var core = typeof(object).Assembly.GetName();
            var coreReference = metadata.AddAssemblyReference(metadata.GetOrAddString(core.Name), core.Version, default, metadata.GetOrAddBlob(core.GetPublicKeyToken()), default, default);
            var missingReference = metadata.AddAssemblyReference(metadata.GetOrAddString(assemblyName + ".Missing"), new Version(1, 0, 0, 0), default, default, default, default);
            var baseType = metadata.AddTypeReference(coreReference, metadata.GetOrAddString("System"), metadata.GetOrAddString("Object"));
            var missingBaseType = metadata.AddTypeReference(missingReference, metadata.GetOrAddString("Missing"), metadata.GetOrAddString("Base"));

            // there are no fields and methods, so the lists of every type start at 1 and are empty
            var fields = MetadataTokens.FieldDefinitionHandle(1);
            var methods = MetadataTokens.MethodDefinitionHandle(1);
            metadata.AddTypeDefinition(default, default, metadata.GetOrAddString("<Module>"), default, fields, methods);
            foreach (var type in types)
                metadata.AddTypeDefinition(TypeAttributes.Public, metadata.GetOrAddString(type.Namespace), metadata.GetOrAddString(type.Name), type.Broken ? missingBaseType : baseType, fields, methods);

            var image = new BlobBuilder();
            new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), new BlobBuilder()).Serialize(image);
            return Assembly.Load(image.ToArray());
        }

    }

}
