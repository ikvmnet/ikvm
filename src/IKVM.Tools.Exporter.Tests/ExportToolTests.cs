using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.CoreLib.Diagnostics;

using Microsoft.VisualStudio.TestTools.UnitTesting;

#if NETCOREAPP3_1_OR_GREATER
using Microsoft.Extensions.DependencyModel;
#endif

namespace IKVM.Tools.Exporter.Tests
{

    [TestClass]
    public class ExportToolTests
    {

        [TestMethod]
        public async Task CanStubCoreLibrary()
        {
            var options = CreateCoreLibraryExportOptions();
            var ret = await ExportTool.ExecuteAsync(options, new NullDiagnosticHandler(), CancellationToken.None);
            ret.Should().Be(0);
            File.Exists(options.Output).Should().BeTrue();
        }

        [TestMethod]
        public async Task ShouldEmitAnnotationForAssemblyMetadataAttribute()
        {
            var options = CreateCoreLibraryExportOptions();
            var ret = await ExportTool.ExecuteAsync(options, new NullDiagnosticHandler(), CancellationToken.None);
            ret.Should().Be(0);

            using var jar = ZipFile.OpenRead(options.Output);

            // AssemblyMetadataAttribute only has a (string key, string value) constructor: both become required elements
            var annotation = ReadMethods(jar, "cli/System/Reflection/AssemblyMetadataAttribute$Annotation.class");
            annotation.Should().HaveCount(2);
            annotation.Should().ContainKey("key").WhoseValue.Should().Be(("()Ljava/lang/String;", false));
            annotation.Should().ContainKey("value").WhoseValue.Should().Be(("()Ljava/lang/String;", false));

            // AllowMultiple = true, so it is repeatable through the container annotation
            var multiple = ReadMethods(jar, "cli/System/Reflection/AssemblyMetadataAttribute$Annotation$__Multiple.class");
            multiple.Should().ContainKey("value").WhoseValue.Should().Be(("()[Lcli/System/Reflection/AssemblyMetadataAttribute$Annotation;", false));
        }

        /// <summary>
        /// Reads the methods of the specified class in the jar, returning their descriptor and whether they have a default value.
        /// </summary>
        /// <param name="jar"></param>
        /// <param name="path"></param>
        /// <returns></returns>
        static Dictionary<string, (string Descriptor, bool HasDefault)> ReadMethods(ZipArchive jar, string path)
        {
            using var clazz = ReadClass(jar, path);

            var methods = new Dictionary<string, (string, bool)>();
            foreach (var method in clazz.Methods)
            {
                var hasDefault = false;
                foreach (var attribute in method.Attributes)
                    if (clazz.Constants.Get(attribute.Name).Value == "AnnotationDefault")
                        hasDefault = true;

                methods.Add(clazz.Constants.Get(method.Name).Value, (clazz.Constants.Get(method.Descriptor).Value, hasDefault));
            }

            return methods;
        }

        /// <summary>
        /// Reads the specified class in the jar.
        /// </summary>
        /// <param name="jar"></param>
        /// <param name="path"></param>
        /// <returns></returns>
        static ClassFile ReadClass(ZipArchive jar, string path)
        {
            var entry = jar.GetEntry(path);
            entry.Should().NotBeNull("{0} should be emitted", path);

            using var buffer = new MemoryStream();
            using (var stream = entry.Open())
                stream.CopyTo(buffer);

            return ClassFile.Read(buffer.ToArray());
        }

        static ExportOptions CreateCoreLibraryExportOptions()
        {
            var options = new ExportOptions()
            {
                NoStdLib = true,
                References =
                {
                    Path.Combine(Path.GetDirectoryName(typeof(ExportToolTests).Assembly.Location), "IKVM.Runtime.dll"),
                    Path.Combine(Path.GetDirectoryName(typeof(ExportToolTests).Assembly.Location), "IKVM.Java.dll"),
                }
            };

#if NETFRAMEWORK
            options.Libraries.Add(RuntimeEnvironment.GetRuntimeDirectory());
            options.Assembly = typeof(object).Assembly.Location;
            options.Output = Path.Combine(Path.GetTempPath(), Path.GetFileName(Path.ChangeExtension(options.Assembly, ".jar")));
#else
            options.References.AddRange(DependencyContext.Default.CompileLibraries.SelectMany(i => i.ResolveReferencePaths()));
            options.Assembly = options.References.First(i => Path.GetFileNameWithoutExtension(i) == "System.Runtime");
            options.Output = Path.Combine(Path.GetTempPath(), Path.GetFileName(Path.ChangeExtension(options.Assembly, ".jar")));
#endif

            return options;
        }

        /// <summary>
        /// The stubs of an assembly that was compiled from Java name the type that they were generated from, and have the
        /// annotations of the Java classes. javac has to know the retention of an annotation, for example.
        /// </summary>
        /// <param name="classForwarding"></param>
        /// <returns></returns>
        [TestMethod]
        [DataRow(false)]
        [DataRow(true)]
        public async Task CanStubAssemblyCompiledFromJava(bool classForwarding)
        {
            var options = CreateCoreLibraryExportOptions();
            options.ClassForwarding = classForwarding;
            options.References.Add(options.Assembly);
            options.Assembly = options.References.First(i => Path.GetFileName(i) == "IKVM.Java.dll");
            options.Output = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".jar");
            options.Namespaces.Add("javax.xml.ws.soap");

            try
            {
                var ret = await ExportTool.ExecuteAsync(options, new NullDiagnosticHandler(), CancellationToken.None);
                ret.Should().Be(0);

                using var jar = ZipFile.OpenRead(options.Output);
                using var clazz = ReadClass(jar, "javax/xml/ws/soap/Addressing.class");
                var origin = (RuntimeInvisibleAnnotationsAttribute)clazz.Attributes.Single(i => clazz.Constants.Get(i.Name).Value == "RuntimeInvisibleAnnotations");
                origin.Annotations.Select(i => clazz.Constants.Get(i.Type).Value).Should().Equal(classForwarding ? ["Likvm/lang/ReferenceClass;", "Likvm/lang/ClassForwardedTo;"] : ["Likvm/lang/ReferenceClass;"]);
                clazz.Constants.Where(i => i.Kind == ConstantKind.Utf8).Select(i => clazz.Constants.Get((Utf8ConstantHandle)i).Value).Should().Contain("javax.xml.ws.soap.Addressing, " + AssemblyName.GetAssemblyName(options.Assembly).FullName);

                var annotations = (RuntimeVisibleAnnotationsAttribute)clazz.Attributes.Single(i => clazz.Constants.Get(i.Name).Value == "RuntimeVisibleAnnotations");
                annotations.Annotations.Select(i => clazz.Constants.Get(i.Type).Value).Should().BeEquivalentTo("Ljava/lang/annotation/Target;", "Ljava/lang/annotation/Retention;", "Ljava/lang/annotation/Documented;", "Ljavax/xml/ws/spi/WebServiceFeatureAnnotation;");
            }
            finally
            {
                File.Delete(options.Output);
            }
        }

        [TestMethod]
        public async Task ShouldHideByRefLikeMembers()
        {
            var assemblyPath = typeof(ExportToolTests).Assembly.Location;
            var baseDir = Path.GetDirectoryName(assemblyPath);

            var options = new ExportOptions()
            {
                NoStdLib = true,
                Assembly = assemblyPath,
                Output = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".jar"),
                Namespaces = { typeof(Fixtures.ByRefLikeMembers).Namespace },
                References =
                {
                    Path.Combine(baseDir, "IKVM.Runtime.dll"),
                    Path.Combine(baseDir, "IKVM.Java.dll"),
                },
                Libraries =
                {
                    baseDir,
                }
            };

#if NETFRAMEWORK
            options.References.Add(typeof(object).Assembly.Location);
            options.Libraries.Add(RuntimeEnvironment.GetRuntimeDirectory());
#else
            options.References.AddRange(DependencyContext.Default.CompileLibraries.SelectMany(i => i.ResolveReferencePaths()).Where(i => Path.GetFileName(i) != Path.GetFileName(assemblyPath)));
#endif

            try
            {
                var ret = await ExportTool.ExecuteAsync(options, new NullDiagnosticHandler(), CancellationToken.None);
                ret.Should().Be(0);

                using var zip = ZipFile.OpenRead(options.Output);
                var entry = zip.GetEntry("cli/" + typeof(Fixtures.ByRefLikeMembers).FullName.Replace('.', '/') + ".class");
                entry.Should().NotBeNull();

                using var stream = entry.Open();
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                var text = System.Text.Encoding.ASCII.GetString(buffer.ToArray());

                // method names appear in the constant pool only if the method was exported
                text.Should().Contain(nameof(Fixtures.ByRefLikeMembers.Supported));
                text.Should().NotContain(nameof(Fixtures.ByRefLikeMembers.InReadOnlySpan));
                text.Should().NotContain(nameof(Fixtures.ByRefLikeMembers.ReadOnlySpanValue));
                text.Should().NotContain(nameof(Fixtures.ByRefLikeMembers.ReturnsReadOnlySpan));
            }
            finally
            {
                if (File.Exists(options.Output))
                    File.Delete(options.Output);
            }
        }

    }

}

namespace IKVM.Tools.Exporter.Tests.Fixtures
{

    public class ByRefLikeMembers
    {

        public void InReadOnlySpan(in ReadOnlySpan<char> value)
        {

        }

        public void ReadOnlySpanValue(ReadOnlySpan<char> value)
        {

        }

        public ReadOnlySpan<char> ReturnsReadOnlySpan()
        {
            return default;
        }

        public void Supported(string value)
        {

        }

    }

}
