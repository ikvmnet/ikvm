#if NET

using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

using FluentAssertions;

using IKVM.Runtime;
using IKVM.Runtime.Vfs;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime.Vfs
{

    /// <summary>
    /// Tests what the VFS serves for assemblies that are in another load context than IKVM.
    /// </summary>
    [TestClass]
    public class VfsLoadContextTests
    {

        /// <summary>
        /// Name of the only resource of each assembly that is created here. The assembly with these tests has a resource of this name as well, with the text
        /// "TEST".
        /// </summary>
        const string ResourceName = "IKVM.Tests.Runtime.Vfs.VfsTestResource.txt";

        /// <summary>
        /// Name of an assembly that is never in the load context of IKVM.
        /// </summary>
        static readonly AssemblyName PluginName = new("IKVM.Tests.VfsLoadContextTests.Plugin") { Version = new Version(1, 0, 0, 0) };

        /// <summary>
        /// Matches the name of a directory that holds the assemblies of a load context.
        /// </summary>
        const string ContextDirectoryPattern = "^_context[1-9][0-9]*$";

        /// <summary>
        /// Directory for the files of the assemblies that are created here.
        /// </summary>
        static string directory;

        [ClassInitialize]
        public static void ClassInitialize(TestContext context)
        {
            directory = Path.Combine(Path.GetTempPath(), "IKVM.Tests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(directory);
        }

        [ClassCleanup]
        public static void ClassCleanup()
        {
            try
            {
                Directory.Delete(directory, true);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Windows keeps the files of assemblies that are still loaded
            }
        }

        [TestMethod]
        [DataRow(true, true)]
        [DataRow(true, false)]
        [DataRow(false, true)]
        [DataRow(false, false)]
        public void ClassGetsResourceOfItsOwnAssembly(bool fromFile, bool sameName)
        {
            var type = (global::java.lang.Class)LoadPlugin("of the plugin", fromFile, sameName).GetType("Plugin.Sample");
            ReadLine(type.getResource("/" + ResourceName).openStream()).Should().Be("of the plugin");
            ReadLine(type.getResourceAsStream("/" + ResourceName)).Should().Be("of the plugin");

            // nothing changes for the assembly in the load context of IKVM, the resource of which starts with a byte order mark
            ReadLine(((global::java.lang.Class)typeof(VfsLoadContextTests)).getResourceAsStream("/" + ResourceName)).Should().EndWith("TEST");
        }

        [TestMethod]
        [DataRow(true, true)]
        [DataRow(true, false)]
        [DataRow(false, true)]
        [DataRow(false, false)]
        public void ClassGetsItsOwnClassFile(bool fromFile, bool sameName)
        {
            var type = (global::java.lang.Class)LoadPlugin("of the plugin", fromFile, sameName).GetType("Plugin.Sample");
            var file = new global::java.io.File(type.getResource("Sample.class").toURI());
            file.isFile().Should().BeTrue();
            file.getParentFile().list().Should().Equal("Sample.class");

            using var stream = new global::java.io.DataInputStream(type.getResourceAsStream("Sample.class"));
            stream.readInt().Should().Be(unchecked((int)0xCAFEBABE));
        }

        [TestMethod]
        [DataRow(true, true)]
        [DataRow(true, false)]
        [DataRow(false, true)]
        [DataRow(false, false)]
        public void CanListClassDirectory(bool fromFile, bool sameName)
        {
            var classes = new global::java.io.File(GetClassesPath(LoadPlugin("of the plugin", fromFile, sameName)));
            classes.isDirectory().Should().BeTrue();
            classes.list().Should().Equal("cli");
            new global::java.io.File(classes, "cli").list().Should().Equal("Plugin");
            new global::java.io.File(classes, "cli/Plugin").list().Should().Equal("Sample.class");
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void ClassOfAssemblyLoadedOnItsOwnGetsResource(bool fromFile)
        {
            // .NET creates a load context for each assembly that is loaded like this
            var assembly = fromFile ? Assembly.LoadFile(CreateFile(PluginName, "of the plugin")) : Assembly.Load(CreateImage(PluginName, "of the plugin"));
            GetDirectoryNames(assembly)[0].Should().MatchRegex(ContextDirectoryPattern);
            ReadLine(((global::java.lang.Class)assembly.GetType("Plugin.Sample")).getResourceAsStream("/" + ResourceName)).Should().Be("of the plugin");
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void AssemblyInLoadContextOfIkvmIsAtTopLevel(bool fromFile)
        {
            var assembly = LoadAssembly(OwnLoadContext, CreateAssemblyName(), "of the load context of IKVM", fromFile);
            GetDirectoryNames(assembly).Should().Equal(GetAssemblyDirectoryName(assembly), "classes");
            ReadResource(assembly).Should().Be("of the load context of IKVM");
        }

        [TestMethod]
        public void AssembliesOfOneLoadContextShareDirectory()
        {
            var loadContext = new AssemblyLoadContext(null);
            var first = LoadAssembly(loadContext, PluginName, "of the plugin", fromFile: true);
            var second = LoadAssembly(loadContext, CreateAssemblyName(), "of its dependency", fromFile: false);

            var contextDirectoryName = GetDirectoryNames(first)[0];
            contextDirectoryName.Should().MatchRegex(ContextDirectoryPattern);
            GetDirectoryNames(first).Should().Equal(contextDirectoryName, GetAssemblyDirectoryName(first), "classes");
            GetDirectoryNames(second).Should().Equal(contextDirectoryName, GetAssemblyDirectoryName(second), "classes");
            ReadResource(first).Should().Be("of the plugin");
            ReadResource(second).Should().Be("of its dependency");
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void EachLoadContextHasItsOwnDirectory(bool fromFile)
        {
            var first = LoadPlugin("of the plugin", fromFile, sameName: false);
            var second = LoadPlugin("of another plugin", fromFile, sameName: false);

            GetDirectoryNames(first)[0].Should().MatchRegex(ContextDirectoryPattern);
            GetDirectoryNames(second)[0].Should().MatchRegex(ContextDirectoryPattern).And.NotBe(GetDirectoryNames(first)[0]);
            ReadResource(first).Should().Be("of the plugin");
            ReadResource(second).Should().Be("of another plugin");
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void DirectoryHasNothingFromElsewhere(bool fromFile)
        {
            var assembly = LoadPlugin("of the plugin", fromFile, sameName: false);
            var names = GetDirectoryNames(assembly);

            // like the top level, the directory exists, but does not tell what is in it
            GetEntry(names[0]).Should().BeAssignableTo<VfsDirectory>().Which.List().Should().BeEmpty();
            GetEntry(names[0], names[1]).Should().BeAssignableTo<VfsDirectory>();

            // the assembly is only in the directory of its load context
            GetEntry(names[1]).Should().BeNull();
            GetEntry(assembly.ManifestModule.ModuleVersionId.ToString("N")).Should().BeNull();

            // and that has neither the assemblies nor the directories of the top level
            var java = typeof(global::java.lang.Object).Assembly;
            GetEntry(GetAssemblyDirectoryName(java)).Should().BeAssignableTo<VfsDirectory>();
            GetEntry(names[0], GetAssemblyDirectoryName(java)).Should().BeNull();
            GetEntry(names[0], java.ManifestModule.ModuleVersionId.ToString("N")).Should().BeNull();
            GetEntry(names[0], names[0]).Should().BeNull();
        }

        [TestMethod]
        [DataRow("_context")]
        [DataRow("_context0")]
        [DataRow("_context0{0}")]
        [DataRow("_context-{0}")]
        [DataRow("_context+{0}")]
        [DataRow("_context {0}")]
        [DataRow("_context{0} ")]
        [DataRow("_context{0}_")]
        [DataRow("_context{0}__1.0.0.0")]
        [DataRow("_context99999999999999999999")]
        [DataRow("_Context{0}")]
        [DataRow("_!context{0}")]
        [DataRow("__context{0}")]
        [DataRow("context{0}")]
        [DataRow("{0}")]
        public void DoesNotFindDirectoryByOtherName(string format)
        {
            var names = GetDirectoryNames(LoadPlugin("of the plugin", fromFile: false, sameName: false));
            GetEntry(names[0], names[1]).Should().BeAssignableTo<VfsDirectory>();

            var name = string.Format(format, names[0].Substring("_context".Length));
            GetEntry(name).Should().BeNull();
            GetEntry(name, names[1]).Should().BeNull();
        }

        [TestMethod]
        public void AssemblyCannotTakeNameOfDirectory()
        {
            var plugin = LoadPlugin("of the plugin", fromFile: false, sameName: false);
            var name = GetDirectoryNames(plugin)[0];

            // an assembly at the top level, which has the name of the directory next to it
            var assembly = LoadAssembly(OwnLoadContext, new AssemblyName(name) { Version = new Version(1, 0, 0, 0) }, "of the assembly", fromFile: true);
            GetDirectoryNames(assembly).Should().Equal("_!" + name.Substring(1), "classes");
            ReadResource(assembly).Should().Be("of the assembly");
            ReadResource(plugin).Should().Be("of the plugin");
        }

        [TestMethod]
        public void AssemblyFoundByLoadContextOfIkvmIsAtTopLevel()
        {
            var loadContext = new AssemblyLoadContext(null);
            var fromFile = LoadAssembly(loadContext, CreateAssemblyName(), "from a file", fromFile: true);
            var fromStream = LoadAssembly(loadContext, CreateAssemblyName(), "from a stream", fromFile: false);

            // this is also how it is with the assemblies of .NET if IKVM is not in the default load context
            Func<AssemblyLoadContext, AssemblyName, Assembly> resolve = (_, name) => loadContext.Assemblies.FirstOrDefault(i => i.GetName().Name == name.Name);
            OwnLoadContext.Resolving += resolve;

            try
            {
                GetDirectoryNames(fromFile).Should().Equal(GetAssemblyDirectoryName(fromFile), "classes");
                ReadResource(fromFile).Should().Be("from a file");

                // the directory of an assembly without a location has the MVID for a name, by which only its own load context finds it
                GetDirectoryNames(fromStream)[0].Should().MatchRegex(ContextDirectoryPattern);
                ReadResource(fromStream).Should().Be("from a stream");
            }
            finally
            {
                OwnLoadContext.Resolving -= resolve;
            }
        }

        [TestMethod]
        public void DynamicAssemblyDoesNotHideAnother()
        {
            var loadContext = new AssemblyLoadContext(null);
            using (loadContext.EnterContextualReflection())
                AssemblyBuilder.DefineDynamicAssembly(PluginName, AssemblyBuilderAccess.Run);

            var assembly = LoadAssembly(loadContext, PluginName, "of the plugin", fromFile: true);
            loadContext.Assemblies.Select(i => i.IsDynamic).Should().Equal(true, false);
            ReadResource(assembly).Should().Be("of the plugin");
        }

        [TestMethod]
        public async Task AllThreadsGetTheSamePath()
        {
            var assembly = LoadPlugin("of the plugin", fromFile: false, sameName: false);
            using var barrier = new Barrier(8);

            var paths = await Task.WhenAll(Enumerable.Range(0, barrier.ParticipantCount).Select(_ => Task.Factory.StartNew(() =>
            {
                barrier.SignalAndWait();
                return GetClassesPath(assembly);
            }, TaskCreationOptions.LongRunning)));

            paths.Should().AllBe(GetClassesPath(assembly));
            ReadResource(assembly).Should().Be("of the plugin");
        }

        [TestMethod]
        [DataRow(true, true)]
        [DataRow(true, false)]
        [DataRow(false, true)]
        [DataRow(false, false)]
        public void AssemblyIsServedAsLongAsItIsInUse(bool fromFile, bool unload)
        {
            var assembly = LoadPluginAndLeaveLoadContext(fromFile, unload);
            var names = GetDirectoryNames(assembly);
            CollectGarbage();

            // the load context is on its way out, and only stays because the assembly is in use
            AssemblyLoadContext.All.Should().NotContain(AssemblyLoadContext.GetLoadContext(assembly));
            GetDirectoryNames(assembly).Should().Equal(names);
            ReadResource(assembly).Should().Be("of the plugin");
        }

        /// <summary>
        /// Loads an assembly into a load context that nobody but the assembly refers to afterwards. This is a method of its own so that no local variable refers
        /// to the load context once it returns.
        /// </summary>
        /// <param name="fromFile"></param>
        /// <param name="unload"><c>true</c> to unload the load context, and <c>false</c> to just forget it</param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static Assembly LoadPluginAndLeaveLoadContext(bool fromFile, bool unload)
        {
            var loadContext = new AssemblyLoadContext(null, isCollectible: true);
            var assembly = LoadAssembly(loadContext, PluginName, "of the plugin", fromFile);
            if (unload)
                loadContext.Unload();

            return assembly;
        }

        [TestMethod]
        [DataRow(true)]
        [DataRow(false)]
        public void DoesNotKeepLoadContextFromBeingUnloaded(bool fromFile)
        {
            var (names, loadContext) = UsePluginAndUnload(fromFile);
            for (var i = 0; i < 20 && loadContext.IsAlive; i++)
                CollectGarbage();

            loadContext.IsAlive.Should().BeFalse();
            GetEntry(names[0]).Should().BeNull();
            GetEntry(names[0], names[1]).Should().BeNull();

            // the old path does not lead to a new load context either
            GetDirectoryNames(LoadPlugin("of another plugin", fromFile, sameName: false))[0].Should().NotBe(names[0]);
            GetEntry(names[0]).Should().BeNull();
        }

        /// <summary>
        /// Lists the classes and reads a resource of an assembly in a load context that is unloaded at the end. This is a method of its own so that no local
        /// variable refers to the load context once it returns. It does not go through Java code, because the runtime keeps the types that Java code uses.
        /// </summary>
        /// <param name="fromFile"></param>
        /// <returns></returns>
        [MethodImpl(MethodImplOptions.NoInlining)]
        static (string[] DirectoryNames, WeakReference LoadContext) UsePluginAndUnload(bool fromFile)
        {
            var loadContext = new AssemblyLoadContext(null, isCollectible: true);
            var assembly = LoadAssembly(loadContext, PluginName, "of the plugin", fromFile);
            var names = GetDirectoryNames(assembly);
            GetEntry(names[0], names[1], "classes", "cli", "Plugin").Should().BeAssignableTo<VfsDirectory>().Which.List().Should().Equal("Sample.class");
            ReadResource(assembly).Should().Be("of the plugin");
            loadContext.Unload();
            return (names, new WeakReference(loadContext, trackResurrection: true));
        }

        /// <summary>
        /// Collects everything that nobody refers to, including what is only free once a finalizer ran.
        /// </summary>
        static void CollectGarbage()
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
        }

        /// <summary>
        /// Gets the load context that IKVM is in.
        /// </summary>
        static AssemblyLoadContext OwnLoadContext => AssemblyLoadContext.GetLoadContext(typeof(JVM).Assembly);

        /// <summary>
        /// Gets the path of the directory with the classes of the assembly.
        /// </summary>
        /// <param name="assembly"></param>
        /// <returns></returns>
        static string GetClassesPath(Assembly assembly)
        {
            return VfsTable.GetAssemblyClassesPath(JVM.Vfs.Context, assembly, JVM.Properties.HomePath);
        }

        /// <summary>
        /// Gets the names of the directories that lead from the directory of all assemblies to the classes of the assembly.
        /// </summary>
        /// <param name="assembly"></param>
        /// <returns></returns>
        static string[] GetDirectoryNames(Assembly assembly)
        {
            var root = Path.Combine(JVM.Properties.HomePath, "assembly") + Path.DirectorySeparatorChar;
            var path = GetClassesPath(assembly);
            path.Should().StartWith(root).And.EndWith(Path.DirectorySeparatorChar.ToString());
            return path.Substring(root.Length, path.Length - root.Length - 1).Split(Path.DirectorySeparatorChar);
        }

        /// <summary>
        /// Gets the name of the directory of the assembly itself: its name with the version and the public key token, or the MVID if it was not loaded from a
        /// file.
        /// </summary>
        /// <param name="assembly"></param>
        /// <returns></returns>
        static string GetAssemblyDirectoryName(Assembly assembly)
        {
            if (assembly.Location == "")
                return assembly.ManifestModule.ModuleVersionId.ToString("N");

            var name = assembly.GetName();
            var token = name.GetPublicKeyToken();
            return token is { Length: > 0 } ? $"{name.Name}__{name.Version}__{Convert.ToHexString(token).ToLowerInvariant()}" : name.Name;
        }

        /// <summary>
        /// Gets the entry with the given path below the directory of all assemblies.
        /// </summary>
        /// <param name="names"></param>
        /// <returns></returns>
        static VfsEntry GetEntry(params string[] names)
        {
            return JVM.Vfs.GetEntry(Path.Combine([JVM.Properties.HomePath, "assembly", .. names]));
        }

        /// <summary>
        /// Reads the resource of an assembly through the path that the VFS gives for it.
        /// </summary>
        /// <param name="assembly"></param>
        /// <returns></returns>
        static string ReadResource(Assembly assembly)
        {
            var file = JVM.Vfs.GetEntry(Path.Combine(VfsTable.GetAssemblyResourcesPath(JVM.Vfs.Context, assembly, JVM.Properties.HomePath), ResourceName)).Should().BeAssignableTo<VfsFile>().Subject;
            using var reader = new StreamReader(file.Open(FileMode.Open, FileAccess.Read));
            return reader.ReadToEnd();
        }

        /// <summary>
        /// Reads the first line of a Java stream.
        /// </summary>
        /// <param name="stream"></param>
        /// <returns></returns>
        static string ReadLine(global::java.io.InputStream stream)
        {
            using var reader = new global::java.io.BufferedReader(new global::java.io.InputStreamReader(stream));
            return reader.readLine();
        }

        /// <summary>
        /// Loads an assembly into a new load context, as an application does with a plugin.
        /// </summary>
        /// <param name="text"></param>
        /// <param name="fromFile"></param>
        /// <param name="sameName"><c>true</c> to give it the name of the assembly with these tests, which is in the load context of IKVM</param>
        /// <returns></returns>
        static Assembly LoadPlugin(string text, bool fromFile, bool sameName)
        {
            return LoadAssembly(new AssemblyLoadContext(null), sameName ? typeof(VfsLoadContextTests).Assembly.GetName() : PluginName, text, fromFile);
        }

        /// <summary>
        /// Creates an assembly and loads it into the load context.
        /// </summary>
        /// <param name="loadContext"></param>
        /// <param name="assemblyName"></param>
        /// <param name="text">text of its resource</param>
        /// <param name="fromFile"><c>true</c> to load it from a file, so that it has a location</param>
        /// <returns></returns>
        static Assembly LoadAssembly(AssemblyLoadContext loadContext, AssemblyName assemblyName, string text, bool fromFile)
        {
            if (fromFile)
                return loadContext.LoadFromAssemblyPath(CreateFile(assemblyName, text));
            else
                return loadContext.LoadFromStream(new MemoryStream(CreateImage(assemblyName, text)));
        }

        /// <summary>
        /// Creates the file of an assembly. It is only created once, because a virus scanner can take seconds for each new file.
        /// </summary>
        /// <param name="assemblyName"></param>
        /// <param name="text">text of its resource</param>
        /// <returns></returns>
        static string CreateFile(AssemblyName assemblyName, string text)
        {
            var path = Path.Combine(directory, $"{assemblyName.Name} {text}.dll");
            if (File.Exists(path) == false)
                File.WriteAllBytes(path, CreateImage(assemblyName, text));

            return path;
        }

        /// <summary>
        /// Gets a name that no other assembly has.
        /// </summary>
        /// <returns></returns>
        static AssemblyName CreateAssemblyName()
        {
            return new AssemblyName("IKVM.Tests.VfsLoadContextTests." + Guid.NewGuid().ToString("N")) { Version = new Version(1, 0, 0, 0) };
        }

        /// <summary>
        /// Creates an assembly with the class Plugin.Sample and a resource.
        /// </summary>
        /// <param name="assemblyName"></param>
        /// <param name="text">text of the resource</param>
        /// <returns></returns>
        static byte[] CreateImage(AssemblyName assemblyName, string text)
        {
            var metadata = new MetadataBuilder();
            var publicKey = assemblyName.GetPublicKey() ?? [];
            metadata.AddModule(0, metadata.GetOrAddString(assemblyName.Name + ".dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
            metadata.AddAssembly(metadata.GetOrAddString(assemblyName.Name), assemblyName.Version, default, metadata.GetOrAddBlob(publicKey), publicKey.Length > 0 ? AssemblyFlags.PublicKey : default, AssemblyHashAlgorithm.Sha1);

            var core = typeof(object).Assembly.GetName();
            var coreReference = metadata.AddAssemblyReference(metadata.GetOrAddString(core.Name), core.Version, default, metadata.GetOrAddBlob(core.GetPublicKeyToken()), default, default);
            var baseType = metadata.AddTypeReference(coreReference, metadata.GetOrAddString("System"), metadata.GetOrAddString("Object"));

            // there are no fields and methods, so the lists of both types start at 1 and are empty
            var fields = MetadataTokens.FieldDefinitionHandle(1);
            var methods = MetadataTokens.MethodDefinitionHandle(1);
            metadata.AddTypeDefinition(default, default, metadata.GetOrAddString("<Module>"), default, fields, methods);
            metadata.AddTypeDefinition(TypeAttributes.Public, metadata.GetOrAddString("Plugin"), metadata.GetOrAddString("Sample"), baseType, fields, methods);

            // the content of a resource follows its length
            var resources = new BlobBuilder();
            resources.WriteInt32(Encoding.UTF8.GetByteCount(text));
            resources.WriteUTF8(text);
            metadata.AddManifestResource(ManifestResourceAttributes.Public, metadata.GetOrAddString(ResourceName), default, 0);

            var image = new BlobBuilder();
            new ManagedPEBuilder(PEHeaderBuilder.CreateLibraryHeader(), new MetadataRootBuilder(metadata), new BlobBuilder(), managedResources: resources).Serialize(image);
            return image.ToArray();
        }

    }

}

#endif
