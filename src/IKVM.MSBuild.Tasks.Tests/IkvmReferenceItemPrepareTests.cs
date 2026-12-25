using System.Collections.Generic;
using System.IO;

using FluentAssertions;

using Microsoft.Build.Framework;
using Microsoft.Build.Utilities;
using Microsoft.VisualStudio.TestTools.UnitTesting;

using Moq;

namespace IKVM.MSBuild.Tasks.Tests
{

    [TestClass]
    public class IkvmReferenceItemPrepareTests
    {

        readonly static string HELLOWORLD1_JAR = @".\helloworld\helloworld-2.0-1\helloworld-2.0.jar";

        /// <summary>
        /// Builds a new task instance with various information.
        /// </summary>
        /// <param name="toolFramework"></param>
        /// <param name="toolVersion"></param>
        /// <returns></returns>
        IkvmReferenceItemPrepare BuildTestTask(string toolFramework, string toolVersion)
        {
            var engine = new Mock<IBuildEngine9>();
            var errors = new List<BuildErrorEventArgs>();
            engine.Setup(x => x.LogErrorEvent(It.IsAny<BuildErrorEventArgs>())).Callback((BuildErrorEventArgs e) => errors.Add(e));

            var t = new IkvmReferenceItemPrepare();
            t.BuildEngine = engine.Object;
            t.ToolVersion = toolVersion;
            t.ToolFramework = toolFramework;
            t.RuntimeAssembly = typeof(IKVM.Runtime.InternalException).Assembly.Location;
            t.References = [new TaskItem(typeof(object).Assembly.Location)];
            t.CacheDir = Path.Combine(Path.GetTempPath(), "ikvm", "cache", "1");
            t.StageDir = Path.Combine(Path.GetTempPath(), "ikvm", "stage", "1");
            return t;
        }

        [TestMethod]
        public void Should_normalize_jar_itemspec()
        {
            var i1 = new TaskItem(Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1 }));
            i1.ItemSpec.Should().Be(Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"));
        }

        [TestMethod]
        public void Should_normalize_dir_itemspec()
        {
            var i1 = new TaskItem(@".\helloworld");
            IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1 }));
            i1.ItemSpec.Should().Be(@"helloworld" + Path.DirectorySeparatorChar);
        }

        [TestMethod]
        public void Should_not_normalize_unknown_itemspec()
        {
            var i1 = new TaskItem("itemspecvalue");
            IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1 }));
            i1.ItemSpec.Should().Be("itemspecvalue");
        }

        [TestMethod]
        public void Should_add_jar_identity_to_compile()
        {
            var i1 = new TaskItem(Path.Combine(".", "helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"));
            IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1 }));
            var c = i1.GetMetadata(IkvmReferenceItemMetadata.Compile);
            c.Split(IkvmReferenceItemMetadata.PropertySeparatorChar).Should().Contain(Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"));
        }

        [TestMethod]
        public void Should_add_dir_identity_to_compile()
        {
            var i1 = new TaskItem(Path.Combine(".", "helloworld"));
            IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1 }));
            var c = i1.GetMetadata(IkvmReferenceItemMetadata.Compile);
            c.Split(IkvmReferenceItemMetadata.PropertySeparatorChar).Should().Contain("helloworld" + Path.DirectorySeparatorChar);
        }

        [TestMethod]
        public void Should_get_default_assembly_name_and_version_from_dir()
        {
            using var dir = new TempClassDirectory("my-lib-1.2");
            var i1 = new TaskItem(dir.Path);
            IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1 }));
            i1.GetMetadata(IkvmReferenceItemMetadata.AssemblyName).Should().Be("my.lib");
            i1.GetMetadata(IkvmReferenceItemMetadata.AssemblyVersion).Should().Be("1.2.0.0");
        }

        [TestMethod]
        public void Should_get_default_assembly_name_without_version_from_dir()
        {
            using var dir = new TempClassDirectory("classes");
            var i1 = new TaskItem(dir.Path);
            IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1 }));
            i1.GetMetadata(IkvmReferenceItemMetadata.AssemblyName).Should().Be("classes");
            i1.GetMetadata(IkvmReferenceItemMetadata.AssemblyVersion).Should().BeEmpty();
        }

        [TestMethod]
        public void Should_validate_dir_compile()
        {
            using var dir = new TempClassDirectory("classes");
            var i1 = new TaskItem(dir.Path);
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyVersion, "1.0");
            var items = IkvmReferenceItem.Import(new[] { i1 });
            IkvmReferenceItemPrepare.AssignMetadata(items);
            IkvmReferenceItemPrepare.GetDiagnostics(items[0]).Should().BeEmpty();
        }

        [TestMethod]
        public async System.Threading.Tasks.Task Should_change_dir_identity_when_dir_contents_change()
        {
            using var dir = new TempClassDirectory("classes");

            async System.Threading.Tasks.Task<string> GetIdentityAsync()
            {
                var i1 = new TaskItem(dir.Path);
                i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyVersion, "1.0");
                var items = IkvmReferenceItem.Import(new[] { i1 });
                IkvmReferenceItemPrepare.AssignMetadata(items);
                return await BuildTestTask("net8.0", "1.0").CalculateIkvmIdentityAsync(items[0], new HashSet<IkvmReferenceItem>(), default);
            }

            var original = await GetIdentityAsync();
            (await GetIdentityAsync()).Should().Be(original);

            File.WriteAllBytes(System.IO.Path.Combine(dir.Path, "a", "A.class"), [0xCA, 0xFE, 0xBA, 0xBF]);
            var modified = await GetIdentityAsync();
            modified.Should().NotBe(original);

            File.WriteAllBytes(System.IO.Path.Combine(dir.Path, "a", "B.class"), [0xCA, 0xFE, 0xBA, 0xBE]);
            (await GetIdentityAsync()).Should().NotBe(modified);
        }

        /// <summary>
        /// A directory of class files beneath the working directory, removed on dispose.
        /// </summary>
        sealed class TempClassDirectory : System.IDisposable
        {

            readonly string root;

            public TempClassDirectory(string name)
            {
                root = System.IO.Path.Combine("dirref", System.Guid.NewGuid().ToString("N"));
                Path = System.IO.Path.Combine(root, name);
                Directory.CreateDirectory(System.IO.Path.Combine(Path, "a"));
                File.WriteAllBytes(System.IO.Path.Combine(Path, "a", "A.class"), [0xCA, 0xFE, 0xBA, 0xBE]);
                File.WriteAllText(System.IO.Path.Combine(Path, "a", "res.properties"), "key=value");
            }

            public string Path { get; }

            public void Dispose()
            {
                if (Directory.Exists(root))
                    Directory.Delete(root, true);
            }

        }

        [TestMethod]
        public void Should_expand_literal_path_to_normalized_relative_path()
        {
            IkvmReferenceItemPrepare.ExpandPath(Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar")).Should().Equal(Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"));
        }

        [TestMethod]
        public void Should_expand_absolute_literal_path_to_relative_path()
        {
            IkvmReferenceItemPrepare.ExpandPath(Path.GetFullPath(Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"))).Should().Equal(Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"));
        }

        [TestMethod]
        public void Should_expand_literal_path_with_backslashes_on_every_platform()
        {
            IkvmReferenceItemPrepare.ExpandPath(HELLOWORLD1_JAR).Should().Equal(Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"));
            IkvmReferenceItemPrepare.ExpandPath(@".\helloworld\helloworld-2.0-1", includeDirectories: true).Should().Equal(Path.Combine("helloworld", "helloworld-2.0-1") + Path.DirectorySeparatorChar);
        }

        [TestMethod]
        public void Should_expand_missing_literal_path_to_nothing()
        {
            IkvmReferenceItemPrepare.ExpandPath(Path.Combine("helloworld", "helloworld-2.0-1", "missing.jar")).Should().BeEmpty();
        }

        [TestMethod]
        public void Should_expand_directory_literal_path_to_nothing()
        {
            IkvmReferenceItemPrepare.ExpandPath(Path.Combine("helloworld", "helloworld-2.0-1")).Should().BeEmpty();
        }

        [TestMethod]
        public void Should_expand_directory_literal_path_when_including_directories()
        {
            IkvmReferenceItemPrepare.ExpandPath(Path.Combine(".", "helloworld", "helloworld-2.0-1"), includeDirectories: true).Should().Equal(Path.Combine("helloworld", "helloworld-2.0-1") + Path.DirectorySeparatorChar);
        }

        [TestMethod]
        public void Should_not_expand_glob_to_directories()
        {
            IkvmReferenceItemPrepare.ExpandPath(Path.Combine("helloworld", "helloworld-2.0-*"), includeDirectories: true).Should().BeEmpty();
        }

        [TestMethod]
        public void Should_expand_filename_wildcard_in_fixed_directory_only()
        {
            IkvmReferenceItemPrepare.ExpandPath(Path.Combine("helloworld", "helloworld-2.0-1", "*.jar")).Should().Equal(Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"));
            IkvmReferenceItemPrepare.ExpandPath(Path.Combine("helloworld", "*.jar")).Should().BeEmpty();
        }

        [TestMethod]
        public void Should_expand_directory_wildcard_into_subdirectories()
        {
            IkvmReferenceItemPrepare.ExpandPath(Path.Combine("helloworld", "**", "*.jar")).Should().BeEquivalentTo(
                Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"),
                Path.Combine("helloworld", "helloworld-2.0-2", "helloworld-2.0.jar"));
            IkvmReferenceItemPrepare.ExpandPath(Path.Combine("helloworld", "helloworld-2.0-*", "helloworld-2.0.jar")).Should().BeEquivalentTo(
                Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"),
                Path.Combine("helloworld", "helloworld-2.0-2", "helloworld-2.0.jar"));
        }

        [TestMethod]
        public void Should_resolve_reference()
        {
            var i1 = new TaskItem(Path.Combine(".", "helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"));
            var i2 = new TaskItem(Path.Combine(".", "helloworld", "helloworld-2.0-2", "helloworld-2.0.jar"));
            i2.SetMetadata(IkvmReferenceItemMetadata.References, Path.Combine(".", "helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"));
            IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1, i2 }));
            var c = i2.GetMetadata(IkvmReferenceItemMetadata.References);
            c.Split(IkvmReferenceItemMetadata.PropertySeparatorChar).Should().Contain(Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"));
        }

        [TestMethod]
        public void Should_get_default_assembly_name_from_jar()
        {
            var i1 = new TaskItem(HELLOWORLD1_JAR);
            IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1 }));
            var c = i1.GetMetadata(IkvmReferenceItemMetadata.AssemblyName);
            c.Should().Be("helloworld");
        }

        [TestMethod]
        public void Should_get_default_assembly_version_from_jar()
        {
            var i1 = new TaskItem(HELLOWORLD1_JAR);
            IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1 }));
            var c = i1.GetMetadata(IkvmReferenceItemMetadata.AssemblyVersion);
            c.Should().Be("2.0.0.0");
        }

        /// <summary>
        /// Assigns the metadata to a copy of the hello world jar, which has no module information, under the given file name.
        /// </summary>
        /// <param name="fileName"></param>
        /// <returns></returns>
        static ITaskItem AssignMetadataToJarNamed(string fileName)
        {
            var dir = Path.Combine("jarname", System.Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);

            try
            {
                var jar = Path.Combine(dir, fileName);
                File.Copy(Path.Combine("helloworld", "helloworld-2.0-1", "helloworld-2.0.jar"), jar);
                var i1 = new TaskItem(jar);
                IkvmReferenceItemPrepare.AssignMetadata(IkvmReferenceItem.Import(new[] { i1 }));
                return i1;
            }
            finally
            {
                Directory.Delete(dir, true);
            }
        }

        [TestMethod]
        public void Should_get_default_assembly_name_from_unversioned_jar()
        {
            var i1 = AssignMetadataToJarNamed("hello-world.jar");
            i1.GetMetadata(IkvmReferenceItemMetadata.AssemblyName).Should().Be("hello.world");
            i1.GetMetadata(IkvmReferenceItemMetadata.AssemblyVersion).Should().BeEmpty();
        }

        [TestMethod]
        public void Should_not_get_default_assembly_version_from_unversioned_jar()
        {
            var i1 = AssignMetadataToJarNamed("v2.jar");
            i1.GetMetadata(IkvmReferenceItemMetadata.AssemblyName).Should().Be("v2");
            i1.GetMetadata(IkvmReferenceItemMetadata.AssemblyVersion).Should().BeEmpty();
        }

        [TestMethod]
        public void Should_fail_when_missing_name()
        {
            var engine = new Mock<IBuildEngine>();
            var errors = new List<BuildErrorEventArgs>();
            engine.Setup(x => x.LogErrorEvent(It.IsAny<BuildErrorEventArgs>())).Callback((BuildErrorEventArgs e) => errors.Add(e));

            var t = new IkvmReferenceItemPrepare();
            t.BuildEngine = engine.Object;
            var i1 = new TaskItem(Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyVersion, "2.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.Compile, Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            t.Items = [i1];
            t.Validate(IkvmReferenceItem.Import(t.Items)).Should().BeFalse();
            errors.Should().Contain(x => x.Code == "IKVMSDK0011");
        }

        [TestMethod]
        public void Should_fail_when_missing_version()
        {
            var engine = new Mock<IBuildEngine>();
            var errors = new List<BuildErrorEventArgs>();
            engine.Setup(x => x.LogErrorEvent(It.IsAny<BuildErrorEventArgs>())).Callback((BuildErrorEventArgs e) => errors.Add(e));

            var t = new IkvmReferenceItemPrepare();
            t.BuildEngine = engine.Object;
            var i1 = new TaskItem(Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyName, "helloworld");
            i1.SetMetadata(IkvmReferenceItemMetadata.Compile, Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            t.Items = [i1];
            t.Validate(IkvmReferenceItem.Import(t.Items)).Should().BeFalse();
            errors.Should().Contain(x => x.Code == "IKVMSDK0012");
        }

        [TestMethod]
        public void Should_fail_when_missing_file_version()
        {
            var engine = new Mock<IBuildEngine>();
            var errors = new List<BuildErrorEventArgs>();
            engine.Setup(x => x.LogErrorEvent(It.IsAny<BuildErrorEventArgs>())).Callback((BuildErrorEventArgs e) => errors.Add(e));

            var t = new IkvmReferenceItemPrepare();
            t.BuildEngine = engine.Object;
            var i1 = new TaskItem(Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyName, "helloworld");
            i1.SetMetadata(IkvmReferenceItemMetadata.Compile, Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            t.Items = [i1];
            t.Validate(IkvmReferenceItem.Import(t.Items)).Should().BeFalse();
            errors.Should().Contain(x => x.Code == "IKVMSDK0013");
        }

        [TestMethod]
        public void Should_fail_when_invalid_version()
        {
            var engine = new Mock<IBuildEngine>();
            var errors = new List<BuildErrorEventArgs>();
            engine.Setup(x => x.LogErrorEvent(It.IsAny<BuildErrorEventArgs>())).Callback((BuildErrorEventArgs e) => errors.Add(e));

            var t = new IkvmReferenceItemPrepare();
            t.BuildEngine = engine.Object;
            var i1 = new TaskItem(Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyName, "helloworld");
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyVersion, "invalid");
            i1.SetMetadata(IkvmReferenceItemMetadata.Compile, Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            t.Items = [i1];
            t.Validate(IkvmReferenceItem.Import(t.Items)).Should().BeFalse();
            errors.Should().Contain(x => x.Code == "IKVMSDK0003");
        }

        [TestMethod]
        public void Should_fail_when_missing_compile()
        {
            var engine = new Mock<IBuildEngine>();
            var errors = new List<BuildErrorEventArgs>();
            engine.Setup(x => x.LogErrorEvent(It.IsAny<BuildErrorEventArgs>())).Callback((BuildErrorEventArgs e) => errors.Add(e));

            var t = new IkvmReferenceItemPrepare();
            t.BuildEngine = engine.Object;
            var i1 = new TaskItem(@"missing");
            t.Items = [i1];
            t.Validate(IkvmReferenceItem.Import(t.Items)).Should().BeFalse();
            errors.Should().Contain(x => x.Code == "IKVMSDK0011");
            errors.Should().Contain(x => x.Code == "IKVMSDK0012");
            errors.Should().Contain(x => x.Code == "IKVMSDK0013");
            errors.Should().Contain(x => x.Code == "IKVMSDK0010");
        }

        [TestMethod]
        public void Should_fail_when_invalid_sources()
        {
            var engine = new Mock<IBuildEngine>();
            var errors = new List<BuildErrorEventArgs>();
            engine.Setup(x => x.LogErrorEvent(It.IsAny<BuildErrorEventArgs>())).Callback((BuildErrorEventArgs e) => errors.Add(e));

            var t = new IkvmReferenceItemPrepare();
            t.BuildEngine = engine.Object;
            var i1 = new TaskItem(Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyName, "helloworld");
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyVersion, "2.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.Compile, Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            i1.SetMetadata(IkvmReferenceItemMetadata.Sources, "invalid");
            t.Items = [i1];
            t.Validate(IkvmReferenceItem.Import(t.Items)).Should().BeFalse();
            errors.Should().Contain(x => x.Code == "IKVMSDK0007");
        }

        [TestMethod]
        public void Should_fail_when_missing_sources()
        {
            var engine = new Mock<IBuildEngine>();
            var errors = new List<BuildErrorEventArgs>();
            engine.Setup(x => x.LogErrorEvent(It.IsAny<BuildErrorEventArgs>())).Callback((BuildErrorEventArgs e) => errors.Add(e));

            var t = new IkvmReferenceItemPrepare();
            t.BuildEngine = engine.Object;
            var i1 = new TaskItem(Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyName, "helloworld");
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyVersion, "2.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.Compile, Path.Combine(".", "helloworld", "helloworld-2.0-1", ".", "helloworld-2.0.jar"));
            i1.SetMetadata(IkvmReferenceItemMetadata.Sources, "missing.java");
            t.Items = [i1];
            t.Validate(IkvmReferenceItem.Import(t.Items)).Should().BeFalse();
            errors.Should().Contain(x => x.Code == "IKVMSDK0009");
        }

        /// <summary>
        /// Builds a basic task item.
        /// </summary>
        /// <param name="itemSpec"></param>
        /// <param name="assemblyName"></param>
        /// <param name="assemblyVersion"></param>
        /// <returns></returns>
        TaskItem BuildItem(string itemSpec, string assemblyName, string assemblyVersion)
        {
            var item = new TaskItem(itemSpec);
            item.SetMetadata(IkvmReferenceItemMetadata.AssemblyName, assemblyName);
            item.SetMetadata(IkvmReferenceItemMetadata.AssemblyVersion, assemblyVersion);
            item.SetMetadata(IkvmReferenceItemMetadata.Compile, itemSpec);
            return item;
        }

        [TestMethod]
        public void Should_assign_identity_to_jar_for_net60()
        {
            var t = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t.Items = [i1];
            t.Execute().Should().BeTrue();
            i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity).Should().BeLowerCased();
            i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity).Should().HaveLength(32);
        }

        [TestMethod]
        public void Should_assign_identity_to_jar_for_net80()
        {
            var t = BuildTestTask("net8.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t.Items = [i1];
            t.Execute().Should().BeTrue();
            i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity).Should().BeLowerCased();
            i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity).Should().HaveLength(32);
        }

        [TestMethod]
        public void Should_assign_identity_to_jar_for_net472()
        {
            var t = BuildTestTask("net472", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t.Items = [i1];
            t.Execute().Should().BeTrue();
            i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity).Should().BeLowerCased();
            i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity).Should().HaveLength(32);
        }

        [TestMethod]
        public void Should_assign_consistent_identity_to_jar_for_net60()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().Be(identity2);
        }

        [TestMethod]
        public void Should_assign_consistent_identity_to_jar_for_net80()
        {
            var t1 = BuildTestTask("net8.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net8.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().Be(identity2);
        }

        [TestMethod]
        public void Should_assign_consistent_identity_to_jar_for_net472()
        {
            var t1 = BuildTestTask("net472", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net472", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().Be(identity2);
        }

        [TestMethod]
        public void Should_vary_by_tool_framework()
        {
            var t1 = BuildTestTask("net472", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var t3 = BuildTestTask("net8.0", "0.0.0");
            var i3 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t3.Items = [i3];
            t3.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity3 = i3.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
            identity1.Should().NotBe(identity3);
            identity2.Should().NotBe(identity1);
            identity2.Should().NotBe(identity3);
            identity3.Should().NotBe(identity1);
            identity3.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_vary_by_tool_version()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.1");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_vary_by_assembly_name()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld1", "0.0.0.0");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld2", "0.0.0.0");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_vary_by_assembly_version()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.1");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_vary_by_debug()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.Debug, "none");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i2.SetMetadata(IkvmReferenceItemMetadata.Debug, "portable");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_not_discard_pdbonly_debug()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.Debug, "none");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i2.SetMetadata(IkvmReferenceItemMetadata.Debug, "pdbonly");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            i2.GetMetadata(IkvmReferenceItemMetadata.Debug).Should().Be("portable");
            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_vary_by_static()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.Static, "false");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i2.SetMetadata(IkvmReferenceItemMetadata.Static, "true");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_vary_by_compile_order()
        {
            var dir = Path.Combine(Path.GetTempPath(), "ikvm", "test", nameof(Should_vary_by_compile_order));
            Directory.CreateDirectory(dir);
            var a = Path.Combine(dir, "a.jar");
            var b = Path.Combine(dir, "b.jar");
            File.WriteAllText(a, "a");
            File.WriteAllText(b, "b");

            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem("ordered", "ordered", "0.0.0.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.Compile, string.Join(IkvmReferenceItemMetadata.PropertySeperatorString, a, b));
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem("ordered", "ordered", "0.0.0.0");
            i2.SetMetadata(IkvmReferenceItemMetadata.Compile, string.Join(IkvmReferenceItemMetadata.PropertySeperatorString, b, a));
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_not_vary_by_full_or_portable_debug()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.Debug, "full");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i2.SetMetadata(IkvmReferenceItemMetadata.Debug, "portable");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().Be(identity2);
        }

        [TestMethod]
        public void Should_vary_by_strict_final_field_semantics()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.StrictFinalFieldSemantics, "false");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i2.SetMetadata(IkvmReferenceItemMetadata.StrictFinalFieldSemantics, "true");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_vary_by_remove_assertions()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.RemoveAssertions, "false");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i2.SetMetadata(IkvmReferenceItemMetadata.RemoveAssertions, "true");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_vary_by_optimize()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.Optimize, "false");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i2.SetMetadata(IkvmReferenceItemMetadata.Optimize, "true");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        [DataRow(null, "true")]
        [DataRow("", "true")]
        [DataRow("true", "true")]
        [DataRow("false", "false")]
        [DataRow("False", "false")]
        public void Should_be_deterministic_unless_turned_off(string deterministic, string expected)
        {
            // items that other SDKs add, such as those of MavenReference, never set the metadata
            var t = BuildTestTask("net6.0", "0.0.0");
            var i = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            if (deterministic != null)
                i.SetMetadata(IkvmReferenceItemMetadata.Deterministic, deterministic);
            t.Items = [i];
            t.Execute().Should().BeTrue();

            i.GetMetadata(IkvmReferenceItemMetadata.Deterministic).Should().Be(expected);
        }

        [TestMethod]
        public void Should_vary_by_deterministic()
        {
            var t1 = BuildTestTask("net6.0", "0.0.0");
            var i1 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i1.SetMetadata(IkvmReferenceItemMetadata.Deterministic, "true");
            t1.Items = [i1];
            t1.Execute().Should().BeTrue();

            var t2 = BuildTestTask("net6.0", "0.0.0");
            var i2 = BuildItem(HELLOWORLD1_JAR, "helloworld", "0.0.0.0");
            i2.SetMetadata(IkvmReferenceItemMetadata.Deterministic, "false");
            t2.Items = [i2];
            t2.Execute().Should().BeTrue();

            var identity1 = i1.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            var identity2 = i2.GetMetadata(IkvmReferenceItemMetadata.IkvmIdentity);
            identity1.Should().NotBe(identity2);
        }

        [TestMethod]
        public void Should_sort_by_reference_order()
        {
            var t = BuildTestTask("net6.0", "0.0.0");

            var i1 = new TaskItem("helloworld1");
            i1.SetMetadata(IkvmReferenceItemMetadata.Compile, HELLOWORLD1_JAR);
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyName, "helloworld1");
            i1.SetMetadata(IkvmReferenceItemMetadata.AssemblyVersion, "0.0.0.0");
            var i2 = new TaskItem("helloworld2");
            i2.SetMetadata(IkvmReferenceItemMetadata.Compile, HELLOWORLD1_JAR);
            i2.SetMetadata(IkvmReferenceItemMetadata.AssemblyName, "helloworld2");
            i2.SetMetadata(IkvmReferenceItemMetadata.AssemblyVersion, "0.0.0.0");
            i2.SetMetadata(IkvmReferenceItemMetadata.References, "helloworld1");
            var i3 = new TaskItem("helloworld3");
            i3.SetMetadata(IkvmReferenceItemMetadata.Compile, HELLOWORLD1_JAR);
            i3.SetMetadata(IkvmReferenceItemMetadata.AssemblyName, "helloworld3");
            i3.SetMetadata(IkvmReferenceItemMetadata.AssemblyVersion, "0.0.0.0");
            i3.SetMetadata(IkvmReferenceItemMetadata.References, "helloworld2");
            t.Items = [i2, i3, i1];
            t.Execute().Should().BeTrue();
            t.Items[0].Should().Be(i1);
            t.Items[1].Should().Be(i2);
            t.Items[2].Should().Be(i3);
        }

    }

}
