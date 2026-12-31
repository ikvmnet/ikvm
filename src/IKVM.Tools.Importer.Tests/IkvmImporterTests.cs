using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Buffers;
using IKVM.ByteCode.Encoding;
using IKVM.Java.Tests.Util;
using IKVM.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using OpCode = System.Reflection.Emit.OpCode;
using OpCodes = System.Reflection.Emit.OpCodes;
using OperandType = System.Reflection.Emit.OperandType;

namespace IKVM.Tools.Importer.Tests
{

    [TestClass]
    public class IkvmImporterTests
    {

        static readonly string TESTBASE = Path.GetDirectoryName(typeof(IkvmImporterTests).Assembly.Location);

        /// <summary>
        /// Methods with calls of <c>at</c>, whose argument is the number of the line that the call is in.
        /// </summary>
        const string LinesSource = """
            package test;

            public class Lines {

                static int at(int line) { return line; }

                static boolean condition() { return true; }

                static int oneLine(boolean b) {
                    return b ? at(10) : at(10);
                }

                static void oneLineAndReturn() {
                    at(14);
                }

                static void statements(boolean b) {
                    at(18);
                    if (b)
                        at(20);
                    else
                        at(22);
                    while (condition())
                        at(24);
                }

                static int expression() {
                    return at(28)
                        + at(29)
                        * at(30);
                }

                static void tryBlocks() {
                    try {
                        at(35);
                    } catch (IllegalStateException e) {
                        at(37);
                    } finally {
                        try {
                            at(40);
                        } finally {
                            at(42);
                        }
                    }
                }

            }
            """;

        [TestMethod]
        [DataRow("net472", "net472", ".NETFramework", "4.7.2")]
        [DataRow("net472", "net481", ".NETFramework", "4.8.1")]
        [DataRow("net8.0", "net8.0", ".NET", "8.0")]
        [DataRow("net8.0", "net10.0", ".NET", "10.0")]
        public async Task CanImportSimpleTest(string ikvmFramework, string targetFramework, string targetFrameworkIdentifier, string targetFrameworkVersion)
        {
            var s = new StreamReader(typeof(IkvmImporterTests).Assembly.GetManifestResourceStream("IKVM.Tools.Importer.Tests.IkvmImporterTests.java")).ReadToEnd();
            var f = new InMemoryCodeUnit("ikvm.tools.importer.tests.IkvmImporterTests", s);
            var c = new InMemoryCompiler([f]);
            c.Compile();
            var j = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n") + ".jar");
            c.WriteJar(j);

            var ikvmLibs = Path.Combine(TESTBASE, "lib", ikvmFramework);
            var libPaths = DotNetSdkUtil.GetPathToReferenceAssemblies(targetFramework, targetFrameworkIdentifier, targetFrameworkVersion);

            // add references to libraries
            var asm = Path.ChangeExtension(j, ".dll");
            var args = new List<string>();
            foreach (var i in libPaths)
                args.Add($"-lib:{i}");
            foreach (var dll in Directory.GetFiles(ikvmLibs, "*.dll"))
                args.Add($"-reference:{dll}");

            // add additional command options
            args.Add($"-runtime:{Path.Combine(ikvmLibs, "IKVM.Runtime.dll")}");
            args.Add("-nostdlib");
            args.Add("-assembly:IKVM.Tools.Importer.Tests.Java");
            args.Add($"-out:{asm}");
            args.Add(j);

            // initiate the import
            var ret = await ImportTool.InvokeAsync(args.ToArray(), CancellationToken.None);
            ret.Should().Be(0);
            File.Exists(asm).Should().BeTrue();
            new FileInfo(asm).Length.Should().BeGreaterThanOrEqualTo(128);
        }

        [TestMethod]
        [DataRow("if (b) x = 1; else f();", false)]
        [DataRow("switch (x) { case 1: x = 2; break; default: f(); }", false)]
        [DataRow("if (b) x = 1; else x = 1 / x;", false)]
        [DataRow("if (b) x = 1; else Other.y = 1;", false)]
        [DataRow("if (b) x = 1; else x = 2;", true)]
        public async Task StaticInitializerIsCheckedForSideEffectsInEveryBranch(string code, bool sideEffectFree)
        {
            // javac ends the first branch with a goto, so the others are behind it
            var j = CompileInitializedClass($"static boolean b; static int x; static {{ {code} }} static void f() {{ x = 3; }}");
            (await IsBeforeFieldInitAsync(j)).Should().Be(sideEffectFree);
        }

        [TestMethod]
        public async Task StaticInitializerIsCheckedForSideEffectsInLoopBody()
        {
            // the Eclipse compiler puts the condition of a loop after its body, and starts with a goto to the condition
            var builder = new ClassFileBuilder(new ClassFormatVersion(49, 0), AccessFlag.Public | AccessFlag.Super, "test/Initialized", "java/lang/Object");
            builder.AddField(AccessFlag.Static, "b", "Z", new AttributeTableBuilder(builder.Constants));

            // static { while (b) Thread.yield(); }
            var code = new IKVM.ByteCode.Buffers.BlobBuilder();
            new CodeBuilder(code)
                .DefineLabel(out var body)
                .DefineLabel(out var condition)
                .Goto(condition)
                .MarkLabel(body)
                .InvokeStatic(builder.Constants.GetOrAddMethodref("java/lang/Thread", "yield", "()V"))
                .MarkLabel(condition)
                .GetStatic(builder.Constants.GetOrAddFieldref("test/Initialized", "b", "Z"))
                .Ifne(body)
                .Return();
            builder.AddMethod(AccessFlag.Static, "<clinit>", "()V", new AttributeTableBuilder(builder.Constants).Code(1, 0, code, e => { }, null));

            var buffer = new IKVM.ByteCode.Buffers.BlobBuilder();
            builder.Serialize(buffer);
            (await IsBeforeFieldInitAsync(WriteJar(new() { ["test/Initialized.class"] = buffer.ToArray() }))).Should().BeFalse();
        }

        [TestMethod]
        [DataRow("if (b) x = 1; else f();", false)]
        [DataRow("if (b) x = 1; else x = 2;", true)]
        public async Task StaticInitializerIsCheckedForSideEffectsWithoutRemovedAssertions(string code, bool sideEffectFree)
        {
            // javac starts the static initializer with a call to Class.desiredAssertionStatus(), which the option removes
            var j = CompileInitializedClass($"static boolean b; static int x; static {{ {code} }} static void f() {{ assert b; x = 3; }}");
            (await IsBeforeFieldInitAsync(j)).Should().BeFalse();
            (await IsBeforeFieldInitAsync(j, "-removeassertions")).Should().Be(sideEffectFree);
        }

        [TestMethod]
        [DataRow("net472", "net472", ".NETFramework", "4.7.2", "-deterministic")]
        [DataRow("net8.0", "net8.0", ".NET", "8.0", "-deterministic")]
        [DataRow("net472", "net472", ".NETFramework", "4.7.2", null)]
        [DataRow("net8.0", "net8.0", ".NET", "8.0", null)]
        public async Task DeterministicImportIsReproducible(string ikvmFramework, string targetFramework, string targetFrameworkIdentifier, string targetFrameworkVersion, string deterministicArg)
        {
            // without an argument the import is deterministic by default
            string[] extraArgs = deterministicArg != null ? [deterministicArg] : [];

            var j = WriteJarWithResource();
            var a = await ImportIntoDirectoryAsync(j, "a", ikvmFramework, targetFramework, targetFrameworkIdentifier, targetFrameworkVersion, extraArgs);
            var b = await ImportIntoDirectoryAsync(j, "b", ikvmFramework, targetFramework, targetFrameworkIdentifier, targetFrameworkVersion, extraArgs);
            File.ReadAllBytes(b).Should().Equal(File.ReadAllBytes(a));
            File.ReadAllBytes(Path.ChangeExtension(b, ".pdb")).Should().Equal(File.ReadAllBytes(Path.ChangeExtension(a, ".pdb")));

            // entry timestamps must not depend on the time of the build, even when both imports land in the same second
            var entries = ReadEmbeddedJarEntries(a);
            entries.Should().Contain(i => i.FullName == "ikvm/tools/importer/tests/resource.txt");
            entries.Should().OnlyContain(i => i.LastWriteTime.DateTime == new DateTime(1980, 1, 1));
        }

        /// <summary>
        /// A catch-any handler that only stores its exception and throws it again becomes a fault block, also if ikvmc
        /// writes symbols and the variable that holds the exception has a name.
        /// </summary>
        [TestMethod]
        public async Task NamedVariableDoesNotTurnFaultBlockIntoCatchBlock()
        {
            // the LocalVariableTable of each method names one variable, which holds a reference and then the exception of a
            // catch-any handler that rethrows it, so with symbols the compiler merges the locals of the two
            var builder = new ClassFileBuilder(new ClassFormatVersion(49, 0), AccessFlag.Public | AccessFlag.Super, "test/A", "java/lang/Object");
            AddMethod("fromString", code => code.Ldc(builder.Constants.GetOrAddString("s")));
            AddMethod("fromObject", code => code.AconstNull().Checkcast(builder.Constants.GetOrAddClass("java/lang/Object")));
            AddMethod("fromNull", code => code.AconstNull());

            void AddMethod(string name, Action<CodeBuilder> emit)
            {
                var buffer = new IKVM.ByteCode.Buffers.BlobBuilder();
                var code = new CodeBuilder(buffer);
                emit(code);
                code.Astore0();
                var start = code.Offset;
                code.InvokeStatic(builder.Constants.GetOrAddMethodref("java/lang/Thread", "yield", "()V"));
                var end = code.Offset;
                code.Return();
                var handler = code.Offset;
                code.Astore0();
                code.Aload0();
                code.Athrow();

                var variables = new AttributeTableBuilder(builder.Constants);
                variables.LocalVariableTable(e => e.LocalVariable(start, (ushort)(code.Offset - start), builder.Constants.GetOrAddUtf8("v"), builder.Constants.GetOrAddUtf8("Ljava/lang/Object;"), 0));
                var attributes = new AttributeTableBuilder(builder.Constants);
                attributes.Code(1, 1, buffer, e => e.Exception(start, end, handler, default), variables);
                builder.AddMethod(AccessFlag.Public | AccessFlag.Static, name, "()V", attributes);
            }

            var classFile = new IKVM.ByteCode.Buffers.BlobBuilder();
            builder.Serialize(classFile);
            var j = WriteJar(new() { ["test/A.class"] = classFile.ToArray() });

            var (ret, _) = await ImportWithDiagnosticsAsync(j, "-debug:portable");
            ret.Should().Be(0);

            // rethrowing ends a fault block, which a catch block can't do
            using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
            var md = pe.GetMetadataReader();
            foreach (var name in new[] { "fromString", "fromObject", "fromNull" })
            {
                var method = md.MethodDefinitions.Select(i => md.GetMethodDefinition(i)).Single(i => md.GetString(i.Name) == name);
                pe.GetMethodBody(method.RelativeVirtualAddress).ExceptionRegions.Should().ContainSingle()
                    .Which.Kind.Should().Be(ExceptionRegionKind.Fault, "{0} rethrows the exception", name);
            }
        }

        [TestMethod]
        public async Task DeterministicImportCanBeTurnedOff()
        {
            var j = WriteJarWithResource();
            var a = await ImportIntoDirectoryAsync(j, "a", "net8.0", "net8.0", ".NET", "8.0", "-deterministic:false");
            var b = await ImportIntoDirectoryAsync(j, "b", "net8.0", "net8.0", ".NET", "8.0", "-deterministic:false");

            // a non-deterministic image gets a random module version id
            ReadModuleVersionId(b).Should().NotBe(ReadModuleVersionId(a));
        }

        /// <summary>
        /// The strings of the methods are in the order of the classes in the jar, so that the assembly is the same on every
        /// computer. The order of a hash table can depend on the number of processors, and that of threads changes with
        /// every run.
        /// </summary>
        [TestMethod]
        [DataRow("net472", "net472", ".NETFramework", "4.7.2")]
        [DataRow("net8.0", "net8.0", ".NET", "8.0")]
        public async Task ClassesAreCompiledInTheOrderOfTheJar(string ikvmFramework, string targetFramework, string targetFrameworkIdentifier, string targetFrameworkVersion)
        {
            // not sorted, so that sorting the classes by name doesn't give the order of the jar
            var names = Enumerable.Range(0, 64).Select(i => $"Class{i * 37 % 64}").ToArray();

            var entries = new Dictionary<string, byte[]>();
            foreach (var name in names)
            {
                var builder = new ClassFileBuilder(new ClassFormatVersion(52, 0), AccessFlag.Public | AccessFlag.Super, $"test/{name}", "java/lang/Object");

                // static String name() { return "<name of the class>"; }
                var code = new IKVM.ByteCode.Buffers.BlobBuilder();
                new CodeBuilder(code)
                    .LoadConstant(builder.Constants.GetOrAddString(name))
                    .Areturn();
                builder.AddMethod(AccessFlag.Public | AccessFlag.Static, "name", "()Ljava/lang/String;", new AttributeTableBuilder(builder.Constants).Code(1, 0, code, e => { }, null));

                var buffer = new IKVM.ByteCode.Buffers.BlobBuilder();
                builder.Serialize(buffer);
                entries.Add($"test/{name}.class", buffer.ToArray());
            }

            var j = WriteJar(entries);
            var asm = await ImportIntoDirectoryAsync(j, Path.GetFileNameWithoutExtension(j), ikvmFramework, targetFramework, targetFrameworkIdentifier, targetFrameworkVersion);

            using var pe = new PEReader(File.OpenRead(asm));
            var md = pe.GetMetadataReader();
            var strings = new List<string>();
            for (var i = md.GetNextHandle(default(UserStringHandle)); i.IsNil == false; i = md.GetNextHandle(i))
                strings.Add(md.GetUserString(i));

            strings.Where(names.Contains).Should().Equal(names);
        }

        [TestMethod]
        public async Task UnsupportedClassVersionIsSummarizedPerJar()
        {
            var j = WriteJar(new()
            {
                ["test/A.class"] = BuildClass(55, "test/A"),
                ["test/B.class"] = BuildClass(55, "test/B"),
                ["test/C.class"] = BuildClass(61, "test/C"),
            });

            var (ret, diagnostics) = await ImportWithDiagnosticsAsync(j);
            ret.Should().Be(0);

            // a single summary instead of a warning per class
            diagnostics.Should().NotContain(i => i.Id == 101);
            var summary = diagnostics.Should().ContainSingle(i => i.Id == 146).Subject;
            summary.Args[0].Should().Be("3");
            summary.Args[1].Should().Be(Path.GetFileName(j));
            summary.Args[2].Should().Be("Java 11 (class file version 55.0), Java 17 (class file version 61.0)");
            summary.Args[3].Should().BeOneOf("test.A", "test.B", "test.C");

            // nothing at all could be compiled from the jar
            var empty = diagnostics.Should().ContainSingle(i => i.Id == 147).Subject;
            empty.Args[0].Should().Be(Path.GetFileName(j));
            empty.Args[1].Should().Be("3");
        }

        [TestMethod]
        public async Task UnsupportedClassVersionDoesNotReportEmptyOutputWhenSomeClassesCompile()
        {
            var j = WriteJar(new()
            {
                ["test/A.class"] = BuildClass(52, "test/A"),
                ["test/B.class"] = BuildClass(55, "test/B"),
            });

            var (ret, diagnostics) = await ImportWithDiagnosticsAsync(j);
            ret.Should().Be(0);

            diagnostics.Should().NotContain(i => i.Id == 101);
            diagnostics.Should().NotContain(i => i.Id == 147);
            var summary = diagnostics.Should().ContainSingle(i => i.Id == 146).Subject;
            summary.Args[0].Should().Be("1");
            summary.Args[2].Should().Be("Java 11 (class file version 55.0)");
            summary.Args[3].Should().Be("test.B");
        }

        [TestMethod]
        public async Task NoJarStubsLeavesNoTraceOfCompiledClassesInJar()
        {
            var j = WriteJar(new()
            {
                ["test/A.class"] = BuildClass(52, "test/A"),
                ["test/B.class"] = BuildClass(55, "test/B"),
                ["test/resource.bin"] = [1, 2, 3],
            });

            var (ret, _) = await ImportWithDiagnosticsAsync(j, "-nojarstubs");
            ret.Should().Be(0);

            // there is no class list, but a class that could not be compiled is still included as a resource
            var entries = ReadEmbeddedJarEntries(Path.ChangeExtension(j, ".dll"));
            entries.Select(i => i.FullName).Should().BeEquivalentTo("test/B.class", "test/resource.bin");
        }

        /// <summary>
        /// Interfaces with a default method, and classes that have inherited it. Hidden and Quiet aren't public, so every interface that extends one of them
        /// has a copy of its method for classes in other assemblies.
        /// </summary>
        static readonly InMemoryCodeUnit[] GreeterLibrary =
        [
            new("library.Greeter", "package library; public interface Greeter { default String greet() { return \"hello\"; } }"),
            new("library.Hidden", "package library; interface Hidden extends Greeter { default String greet() { return \"hi\"; } }"),
            new("library.First", "package library; public interface First extends Hidden { }"),
            new("library.Second", "package library; public interface Second extends Hidden { }"),
            new("library.Polite", "package library; public interface Polite extends Hidden { default String greet() { return \"good morning\"; } }"),
            new("library.Both", "package library; public interface Both extends Hidden, Polite { }"),
            new("library.Quiet", "package library; interface Quiet extends Hidden { default String greet() { return \"psst\"; } }"),
            new("library.Whisper", "package library; public interface Whisper extends Quiet, First { }"),
            new("library.Speaker", "package library; public interface Speaker { }"),
            new("library.GreeterBase", "package library; public class GreeterBase implements Greeter { }"),
            new("library.FirstBase", "package library; public class FirstBase implements First { }"),
            new("library.HiddenBase", "package library; class HiddenBase implements Greeter { }"),
            new("library.VisibleBase", "package library; public class VisibleBase extends HiddenBase { }"),
        ];

        /// <summary>
        /// Path of the assembly that <see cref="GreeterLibrary"/> was imported into.
        /// </summary>
        static readonly Lazy<Task<string>> greeterAssembly = new(() => ImportGreeterLibraryAsync());

        /// <summary>
        /// A class inherits the most specific default method of its interfaces, in whatever order it names them, and also if its superclass in another
        /// assembly has inherited a less specific one. If an interface that isn't public declares the method, a copy is called.
        /// </summary>
        /// <param name="host"></param>
        /// <param name="expected">The interface whose method is called.</param>
        [TestMethod]
        [DataRow("class Host implements First", "library.First")]
        [DataRow("class Host implements First, Second", "library.First")]
        [DataRow("class Host implements First, Polite", "library.Polite")]
        [DataRow("class Host implements Polite, First", "library.Polite")]
        [DataRow("class Host implements Both", "library.Polite")]
        [DataRow("class Host implements Whisper", "library.Whisper")]
        [DataRow("class Host extends Parent implements Greeter", "library.First")]
        [DataRow("class Host extends Parent implements Polite", "library.Polite")]
        [DataRow("class Host extends GreeterBase implements First", "library.First")]
        [DataRow("class Host extends GreeterBase implements First, Polite", "library.Polite")]
        [DataRow("class Host extends GreeterBase implements Polite, First", "library.Polite")]
        [DataRow("class Host extends VisibleBase implements Polite", "library.Polite")]
        public async Task ClassInheritsMostSpecificDefaultMethod(string host, string expected)
        {
            var greet = await ImportGreetAsync(host, await greeterAssembly.Value);
            greet.Should().NotBeNull();
            greet.Value.Interface.Should().Be(expected);

            // a call through the superclass only finds the method if it overrides the one that the superclass has inherited
            greet.Value.Attributes.HasFlag(System.Reflection.MethodAttributes.NewSlot).Should().Be(!host.Contains("extends"));
        }

        /// <summary>
        /// A class needs no method of its own if its superclass has inherited the most specific one already.
        /// </summary>
        /// <param name="host"></param>
        [TestMethod]
        [DataRow("class Host extends FirstBase implements Greeter")]
        [DataRow("class Host extends FirstBase implements First, Second")]
        public async Task ClassKeepsDefaultMethodOfSuperclass(string host)
        {
            var greet = await ImportGreetAsync(host, await greeterAssembly.Value);
            greet.Should().BeNull();
        }

        /// <summary>
        /// If only one of two unrelated methods that a class inherits has code, that one is called (JVMS 5.4.3.3). javac refuses such a class, but an
        /// interface can get another method after the class was compiled.
        /// </summary>
        [TestMethod]
        public async Task AbstractMethodDoesNotReplaceDefaultMethodOfSuperclass()
        {
            var library = await ImportGreeterLibraryAsync(new InMemoryCodeUnit("library.Speaker", "package library; public interface Speaker { String greet(); }"));
            var greet = await ImportGreetAsync("class Host extends GreeterBase implements Speaker", library);
            greet.Should().BeNull();
        }

        [TestMethod]
        [DataRow("library")]
        [DataRow("exe")]
        public async Task AnnotationsOnAssemblyClassAreAppliedToAssembly(string target)
        {
            var c = new InMemoryCompiler([
                new InMemoryCodeUnit("assembly", "@Deprecated class assembly { }"),
                new InMemoryCodeUnit("test.Main", "package test; public class Main { public static void main(String[] args) { } }"),
            ]);
            c.Compile();

            // the search for a main method stops at the first one, so put the class that has it last
            var j = WriteJar(new()
            {
                ["assembly.class"] = c.GetClassBytes("assembly"),
                ["test/Main.class"] = c.GetClassBytes("test.Main"),
            });

            var (ret, diagnostics) = await ImportWithDiagnosticsAsync(j, $"-target:{target}");
            ret.Should().Be(0);
            diagnostics.Should().ContainSingle(i => i.Id == 137);

            using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
            var md = pe.GetMetadataReader();
            var attributes = md.GetAssemblyDefinition().GetCustomAttributes()
                .Select(i => md.GetCustomAttribute(i).Constructor)
                .Where(i => i.Kind == HandleKind.MemberReference)
                .Select(i => md.GetMemberReference((MemberReferenceHandle)i).Parent)
                .Where(i => i.Kind == HandleKind.TypeReference)
                .Select(i => md.GetTypeReference((TypeReferenceHandle)i))
                .Select(i => md.GetString(i.Namespace) + "." + md.GetString(i.Name));
            attributes.Should().Contain("java.lang.DeprecatedAttribute");
            md.TypeDefinitions.Select(i => md.GetString(md.GetTypeDefinition(i).Name)).Should().Contain("Main").And.NotContain("assembly");
        }

        [TestMethod]
        public async Task MainMethodSearchSkipsClassThatCannotBeRead()
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("test.Main", "package test; public class Main { public static void main(String[] args) { } }")]);
            c.Compile();
            var main = c.GetClassBytes("test.Main");

            // the search for a main method stops at the first one, so put the class that has it last
            var j = WriteJar(new()
            {
                ["test/Truncated.class"] = main.Take(60).ToArray(),
                ["test/Main.class"] = main,
            });

            var (ret, diagnostics) = await ImportWithDiagnosticsAsync(j, "-target:exe");
            ret.Should().Be(0);

            // the class is reported like it is when importing a library
            diagnostics.Should().ContainSingle(i => i.Id == 101).Which.Args[0].Should().Be("test.Truncated");
        }

        [TestMethod]
        [DataRow("embedded")]
        [DataRow("portable")]
        public async Task DebugSymbolsAreWritten(string debug)
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("test.Main", "package test;\npublic class Main {\n    public static int f(int x) {\n        return x + 1;\n    }\n}\n")]);
            c.Compile();
            var j = WriteJar(new() { ["test/Main.class"] = c.GetClassBytes("test.Main") });

            var (ret, _) = await ImportWithDiagnosticsAsync(j, $"-debug:{debug}");
            ret.Should().Be(0);

            var asm = Path.ChangeExtension(j, ".dll");
            var pdb = Path.ChangeExtension(j, ".pdb");
            using var pe = new PEReader(File.OpenRead(asm));
            var entries = pe.ReadDebugDirectory();

            // the code view entry identifies the PDB whether it is embedded or not
            var codeView = pe.ReadCodeViewDebugDirectoryData(entries.Single(i => i.Type == DebugDirectoryEntryType.CodeView));
            codeView.Path.TrimEnd('\0').Should().Be(Path.GetFileName(pdb));

            MetadataReaderProvider provider;
            if (debug == "embedded")
            {
                File.Exists(pdb).Should().BeFalse();
                provider = pe.ReadEmbeddedPortablePdbDebugDirectoryData(entries.Single(i => i.Type == DebugDirectoryEntryType.EmbeddedPortablePdb));
            }
            else
            {
                entries.Should().NotContain(i => i.Type == DebugDirectoryEntryType.EmbeddedPortablePdb);
                provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(pdb));
            }

            using (provider)
            {
                var md = provider.GetMetadataReader();
                new BlobContentId(md.DebugMetadataHeader.Id).Guid.Should().Be(codeView.Guid);
                md.Documents.Select(i => md.GetString(md.GetDocument(i).Name)).Should().Equal("Main.java");

                // the sequence points of the method carry its source lines
                var lines = md.MethodDebugInformation
                    .Select(md.GetMethodDebugInformation)
                    .Where(i => i.SequencePointsBlob.IsNil == false)
                    .SelectMany(i => i.GetSequencePoints())
                    .Where(i => i.IsHidden == false)
                    .Select(i => i.StartLine);
                lines.Should().Contain(4);
            }
        }

        [TestMethod]
        public async Task StaticInitializerThatCopiesConstantFieldIsKept()
        {
            // javac inlines constants, so it never reads one back like this
            static byte[] BuildClassWithConstant(string name, bool copy)
            {
                var builder = new ClassFileBuilder(new ClassFormatVersion(49, 0), AccessFlag.Public | AccessFlag.Super, name, "java/lang/Object");
                builder.AddField(AccessFlag.Public | AccessFlag.Static | AccessFlag.Final, "A", "I", new AttributeTableBuilder(builder.Constants).ConstantValue(5));
                builder.AddField(AccessFlag.Public | AccessFlag.Static, "x", "I", new AttributeTableBuilder(builder.Constants));

                var code = new IKVM.ByteCode.Buffers.BlobBuilder();
                var clinit = new CodeBuilder(code);
                if (copy)
                    clinit.GetStatic(builder.Constants.GetOrAddFieldref(name, "A", "I"));
                else
                    clinit.Iconst0();

                clinit.PutStatic(builder.Constants.GetOrAddFieldref(name, "x", "I")).Return();
                builder.AddMethod(AccessFlag.Static, "<clinit>", "()V", new AttributeTableBuilder(builder.Constants).Code(1, 0, code, e => { }, null));

                var buffer = new IKVM.ByteCode.Buffers.BlobBuilder();
                builder.Serialize(buffer);
                return buffer.ToArray();
            }

            var j = WriteJar(new()
            {
                ["test/CopiesConstant.class"] = BuildClassWithConstant("test/CopiesConstant", true),
                ["test/StoresZero.class"] = BuildClassWithConstant("test/StoresZero", false),
            });

            var (ret, _) = await ImportWithDiagnosticsAsync(j);
            ret.Should().Be(0);

            using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
            var md = pe.GetMetadataReader();
            var initialized = md.TypeDefinitions
                .Select(md.GetTypeDefinition)
                .Where(i => i.GetMethods().Any(m => md.GetString(md.GetMethodDefinition(m).Name) == ".cctor"))
                .Select(i => md.GetString(i.Name));

            // an initializer that only stores zero does nothing, and is left out
            initialized.Should().BeEquivalentTo("CopiesConstant");
        }

        /// <summary>
        /// .NET Framework can't load an interface that has an instance method with code. The method that is added for an
        /// invokespecial on another object than 'this' must not be one.
        /// </summary>
        [TestMethod]
        [DataRow("net472", "net472", ".NETFramework", "4.7.2")]
        [DataRow("net8.0", "net8.0", ".NET", "8.0")]
        public async Task InterfaceHasNoInstanceMethodWithCode(string ikvmFramework, string targetFramework, string targetFrameworkIdentifier, string targetFrameworkVersion)
        {
            var builder = new ClassFileBuilder(new ClassFormatVersion(52, 0), AccessFlag.Public | AccessFlag.Interface | AccessFlag.Abstract, "test/Named", "java/lang/Object");

            // default String name() { return "name"; }
            var name = new IKVM.ByteCode.Buffers.BlobBuilder();
            new CodeBuilder(name)
                .LoadConstant(builder.Constants.GetOrAddString("name"))
                .Areturn();
            builder.AddMethod(AccessFlag.Public, "name", "()Ljava/lang/String;", new AttributeTableBuilder(builder.Constants).Code(1, 1, name, e => { }, null));

            // the Kotlin compiler writes static methods like this one, javac doesn't
            var call = new IKVM.ByteCode.Buffers.BlobBuilder();
            new CodeBuilder(call)
                .Aload0()
                .InvokeSpecial(builder.Constants.GetOrAddInterfaceMethodref("test/Named", "name", "()Ljava/lang/String;"))
                .Areturn();
            builder.AddMethod(AccessFlag.Public | AccessFlag.Static, "call", "(Ltest/Named;)Ljava/lang/String;", new AttributeTableBuilder(builder.Constants).Code(1, 1, call, e => { }, null));

            var buffer = new IKVM.ByteCode.Buffers.BlobBuilder();
            builder.Serialize(buffer);
            var j = WriteJar(new() { ["test/Named.class"] = buffer.ToArray() });
            var asm = await ImportIntoDirectoryAsync(j, "a", ikvmFramework, targetFramework, targetFrameworkIdentifier, targetFrameworkVersion);

            using var pe = new PEReader(File.OpenRead(asm));
            var md = pe.GetMetadataReader();
            var type = md.TypeDefinitions.Select(md.GetTypeDefinition).Single(i => md.GetString(i.Name) == "Named");
            var methods = type.GetMethods()
                .Select(md.GetMethodDefinition)
                .Where(i => (i.Attributes & (System.Reflection.MethodAttributes.Static | System.Reflection.MethodAttributes.Abstract)) == 0)
                .Select(i => md.GetString(i.Name));
            methods.Should().BeEmpty();
        }

        [TestMethod]
        public async Task ModuleInfoAndMultiReleaseEntriesAreNotCompiled()
        {
            var j = WriteJar(new()
            {
                ["test/A.class"] = BuildClass(52, "test/A"),
                ["module-info.class"] = BuildClass(53, "module-info"),
                ["META-INF/versions/11/test/A.class"] = BuildClass(55, "test/A"),
            });

            var (ret, diagnostics) = await ImportWithDiagnosticsAsync(j);
            ret.Should().Be(0);

            // a Java 8 runtime never loads these as classes, so they are not reported as failures
            diagnostics.Should().NotContain(i => i.Id == 101 || i.Id == 135 || i.Id == 146 || i.Id == 147);
        }

        [TestMethod]
        [DataRow("-warnaserror")]
        [DataRow("-warnaserror:IKVM0101")]
        [DataRow("-warnaserror:0105,0101")]
        [DataRow("-warnaserror IKVM0101")]
        [DataRow("-warnaserror ,NU1605,IKVM0101")]
        [DataRow("-warnaserror nullable,IKVM0101")]
        public async Task WarnAsErrorReportsWarningAsError(string options)
        {
            var j = WriteJarWithTruncatedClass();

            var (ret, _) = await ImportWithDiagnosticsAsync(j, options.Split([' '], StringSplitOptions.RemoveEmptyEntries));
            ret.Should().Be(1);
            ReadDiagnosticLevels(j).Should().ContainSingle(i => i.Id == 101).Which.Level.Should().Be("error");
            File.Exists(Path.ChangeExtension(j, ".dll")).Should().BeFalse();
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("-warnaserror:IKVM0105")]
        [DataRow("-warnaserror ,NU1605")]
        [DataRow("-warnaserror nullable")]
        [DataRow("-warnaserror:nullable,AVLN:0005,MY-001")]
        [DataRow("-nowarn:IKVM0101 -warnaserror")]
        public async Task WarnAsErrorLeavesOtherWarningsAlone(string options)
        {
            var j = WriteJarWithTruncatedClass();

            var (ret, _) = await ImportWithDiagnosticsAsync(j, options.Split([' '], StringSplitOptions.RemoveEmptyEntries));
            ret.Should().Be(0);
            ReadDiagnosticLevels(j).Should().NotContain(i => i.Level == "error");
            File.Exists(Path.ChangeExtension(j, ".dll")).Should().BeTrue();
        }

        [TestMethod]
        public async Task WarnAsErrorListCanHaveSpaces()
        {
            var j = WriteJarWithTruncatedClass();

            var (ret, _) = await ImportWithDiagnosticsAsync(j, "-warnaserror", "CS8600; IKVM0101");
            ret.Should().Be(1);
            ReadDiagnosticLevels(j).Should().ContainSingle(i => i.Id == 101).Which.Level.Should().Be("error");
        }

        [TestMethod]
        public async Task WarnAsErrorListGivesBackInputFile()
        {
            var j = WriteJar(new() { ["test/A.class"] = BuildClass(52, "test/A") });
            var truncated = WriteJarWithTruncatedClass();

            // the second jar is an input, so its class is compiled and fails
            var (ret, _) = await ImportWithDiagnosticsAsync(j, "-warnaserror", "IKVM0101", truncated);
            ret.Should().Be(1);
            ReadDiagnosticLevels(j).Should().ContainSingle(i => i.Id == 101).Which.Level.Should().Be("error");
        }

        [TestMethod]
        [DataRow("-warnaserror")]
        [DataRow("-warnaserror:nullable -warnaserror")]
        public async Task WarnAsErrorDoesNotTakeInputFile(string options)
        {
            var j = WriteJar(new() { ["test/A.class"] = BuildClass(52, "test/A") });
            var truncated = WriteJarWithTruncatedClass();

            // the command line is refused before anything is logged
            File.WriteAllText(Path.ChangeExtension(j, ".log"), "");

            // the jar used to be taken as the value of the option and left out of the assembly without a word
            var (ret, _) = await ImportWithDiagnosticsAsync(j, [.. options.Split(' '), truncated]);
            ret.Should().Be(1);
            File.Exists(Path.ChangeExtension(j, ".dll")).Should().BeFalse();
        }

        [TestMethod]
        public async Task ReportedErrorFailsImport()
        {
            var j = WriteJar(new() { ["test/A.class"] = BuildClass(52, "test/A") });
            var missing = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n") + ".jar");

            // a missing input is reported as an error, and the import goes on with the other inputs
            var (ret, _) = await ImportWithDiagnosticsAsync(j, missing);
            ret.Should().Be(1);
            ReadDiagnosticLevels(j).Should().ContainSingle(i => i.Id == 4005).Which.Level.Should().Be("error");
            File.Exists(Path.ChangeExtension(j, ".dll")).Should().BeFalse();
        }

        /// <summary>
        /// Writes a jar with a class that compiles and a truncated class, which is reported as warning IKVM0101.
        /// </summary>
        /// <returns></returns>
        static string WriteJarWithTruncatedClass()
        {
            return WriteJar(new()
            {
                ["test/A.class"] = BuildClass(52, "test/A"),
                ["test/Truncated.class"] = BuildClass(52, "test/Truncated").Take(20).ToArray(),
            });
        }

        /// <summary>
        /// Reads the ID and level of the diagnostics that <see cref="ImportWithDiagnosticsAsync"/> logged for the jar.
        /// </summary>
        /// <param name="jar"></param>
        /// <returns></returns>
        static List<(int Id, string Level)> ReadDiagnosticLevels(string jar)
        {
            var diagnostics = new List<(int Id, string Level)>();
            foreach (var line in File.ReadAllLines(Path.ChangeExtension(jar, ".log")))
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                using var json = JsonDocument.Parse(line);
                diagnostics.Add((json.RootElement.GetProperty("id").GetInt32(), json.RootElement.GetProperty("level").GetString()));
            }

            return diagnostics;
        }

        [TestMethod]
        [DataRow("none")]
        [DataRow("portable")]
        public async Task CanImportModule(string debug)
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("test.Hello", "package test; public class Hello { public static String greet(String n) { return \"Hello, \" + n; } }")]);
            c.Compile();
            var j = WriteJar(new() { ["test/Hello.class"] = c.GetClassBytes("test.Hello") });

            var (ret, _) = await ImportWithDiagnosticsAsync(j, "-target:module", $"-debug:{debug}");
            ret.Should().Be(0);

            // a module has no manifest, so it is not an assembly, but it holds the compiled class
            var module = Path.ChangeExtension(j, ".dll");
            using var pe = new PEReader(File.OpenRead(module));
            var md = pe.GetMetadataReader();
            md.IsAssembly.Should().BeFalse();
            md.GetString(md.GetModuleDefinition().Name).Should().Be(Path.GetFileName(module));
            md.TypeDefinitions.Select(md.GetTypeDefinition).Should().Contain(i => md.GetString(i.Namespace) == "test" && md.GetString(i.Name) == "Hello");
            File.Exists(Path.ChangeExtension(j, ".pdb")).Should().Be(debug == "portable");
        }

        /// <summary>
        /// Every branch gets its short form if its target is near. The opcodes for that come from IKVM.Reflection.
        /// </summary>
        /// <returns></returns>
        [TestMethod]
        public async Task NearBranchesAreShort()
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("test.Branches", """
                package test;

                public class Branches {

                    static int count;

                    static void compareInts(int a, int b) {
                        if (a == 0) count++;
                        if (a != 0) count++;
                        if (a == b) count++;
                        if (a != b) count++;
                        if (a < b) count++;
                        if (a <= b) count++;
                        if (a > b) count++;
                        if (a >= b) count++;
                    }

                    static void compareDoubles(double a, double b) {
                        if (a == b) count++;
                        if (a < b) count++;
                        if (a <= b) count++;
                        if (a > b) count++;
                        if (a >= b) count++;
                    }

                    static void loop(int a) {
                        while (a-- > 0) count++;
                    }

                    static void leaveTryBlock() {
                        try { count++; } catch (RuntimeException e) { count = 0; }
                    }

                }
                """)]);
            c.Compile();
            var j = WriteJar(new() { ["test/Branches.class"] = c.GetClassBytes("test.Branches") });

            var (ret, _) = await ImportWithDiagnosticsAsync(j);
            ret.Should().Be(0);

            var branches = ReadBranches(Path.ChangeExtension(j, ".dll"), "Branches");
            branches["compareInts"].Should().Equal("brtrue.s", "brfalse.s", "brfalse.s", "beq.s", "bge.s", "bgt.s", "ble.s", "blt.s");
            branches["compareDoubles"].Should().Equal("bne.un.s", "bge.un.s", "bgt.un.s", "ble.un.s", "blt.un.s");
            branches["loop"].Should().Equal("ble.s", "br.s");
            branches["leaveTryBlock"].Should().Contain("leave.s");
        }

        /// <summary>
        /// With debugging symbols, the code of every line begins with a <c>nop</c>, unless it is optimized. A line of these methods takes 7 bytes with it and 6 without, so a short branch
        /// reaches over 18 or 21 lines.
        /// </summary>
        /// <param name="options"></param>
        /// <param name="reach">The number of lines that a short branch reaches over.</param>
        /// <returns></returns>
        [TestMethod]
        [DataRow("-debug:portable", 18)]
        [DataRow("-debug:portable -optimize", 21)]
        public async Task LinesCountForTheLengthOfBranches(string options, int reach)
        {
            var methods = Enumerable.Range(16, 8).Select(i => $"static void lines{i}(boolean b) {{ if (b) {{ {string.Concat(Enumerable.Repeat("\n count = 1;", i))} }} }}");
            var c = new InMemoryCompiler([new InMemoryCodeUnit("test.Branches", $"package test; public class Branches {{ static int count; {string.Join("\n", methods)} }}")]);
            c.Compile();
            var j = WriteJar(new() { ["test/Branches.class"] = c.GetClassBytes("test.Branches") });

            var (ret, _) = await ImportWithDiagnosticsAsync(j, options.Split(' '));
            ret.Should().Be(0);

            var branches = ReadBranches(Path.ChangeExtension(j, ".dll"), "Branches");
            for (int i = 16; i < 24; i++)
                branches["lines" + i].Should().Equal(i <= reach ? "brfalse.s" : "brfalse");
        }

        /// <summary>
        /// Every call has the line of the source, in the attribute for Java's stack traces and in the debugging symbols.
        /// </summary>
        /// <param name="options"></param>
        /// <returns></returns>
        [TestMethod]
        [DataRow("-debug:portable")]
        [DataRow("-debug:portable -optimize")]
        public async Task CallsHaveTheirLine(string options)
        {
            var path = await ImportLinesAsync(options);
            using var pe = new PEReader(File.OpenRead(path));
            using var symbols = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(path, ".pdb")));
            var md = pe.GetMetadataReader();
            var pdb = symbols.GetMetadataReader();
            var lines = new List<int>();

            foreach (var handle in ReadMethods(md, "Lines").Values)
            {
                // in a debug build, a nop can stand between a call and its argument
                var instructions = ReadInstructions(pe, md.GetMethodDefinition(handle)).Where(i => i.OpCode != OpCodes.Nop).ToList();
                var points = pdb.GetMethodDebugInformation(handle).GetSequencePoints().ToArray();
                points.Select(i => i.Offset).Should().BeInAscendingOrder().And.OnlyHaveUniqueItems();

                for (int i = 1; i < instructions.Count; i++)
                {
                    if (instructions[i].OpCode != OpCodes.Call || instructions[i - 1].OpCode != OpCodes.Ldc_I4_S)
                        continue;

                    var line = instructions[i - 1].Operand;
                    ReadLineNumber(md, handle, instructions[i].Offset).Should().Be(line);
                    points.Last(p => p.Offset <= instructions[i].Offset).StartLine.Should().Be(line);
                    lines.Add(line);
                }
            }

            // javac copies the code of a finally block
            lines.Distinct().Should().BeEquivalentTo([10, 14, 18, 20, 22, 24, 28, 29, 30, 35, 37, 40, 42]);
        }

        /// <summary>
        /// In a debug build, every sequence point has a <c>nop</c>, so that a debugger can stop at each of them.
        /// </summary>
        /// <returns></returns>
        [TestMethod]
        public async Task DebugCodeHasNopForEveryLine()
        {
            var path = await ImportLinesAsync("-debug:portable");
            using var pe = new PEReader(File.OpenRead(path));
            using var symbols = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(path, ".pdb")));
            var md = pe.GetMetadataReader();
            var pdb = symbols.GetMetadataReader();

            foreach (var handle in ReadMethods(md, "Lines").Values)
            {
                var points = pdb.GetMethodDebugInformation(handle).GetSequencePoints().Select(i => i.Offset);
                ReadNops(pe, md.GetMethodDefinition(handle)).Should().NotBeEmpty().And.Equal(points);
            }
        }

        /// <summary>
        /// Optimized code has no <c>nop</c> for its lines, because the JIT counts it when it decides whether to inline a method. Only a method with several lines begins with one. .NET gives
        /// offset 0 for machine code that it can't assign to an instruction, so this offset must not have the first line, unless there is no other.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="line">The line for offset 0, or -1 if it has none.</param>
        /// <returns></returns>
        [TestMethod]
        [DataRow("oneLine", 10)]
        [DataRow("oneLineAndReturn", 14)]
        [DataRow("statements", -1)]
        [DataRow("expression", -1)]
        [DataRow("tryBlocks", -1)]
        public async Task OptimizedCodeHasNoNopForEveryLine(string name, int line)
        {
            using var pe = new PEReader(File.OpenRead(await ImportLinesAsync("-debug:portable -optimize")));
            var md = pe.GetMetadataReader();
            var handle = ReadMethods(md, "Lines")[name];

            ReadNops(pe, md.GetMethodDefinition(handle)).Should().Equal(line == -1 ? new[] { 0 } : new int[0]);
            ReadLineNumber(md, handle, 0).Should().Be(line);
        }

        /// <summary>
        /// Imports the class in <see cref="LinesSource"/> and returns the path of the assembly.
        /// </summary>
        /// <param name="options"></param>
        /// <returns></returns>
        static async Task<string> ImportLinesAsync(string options)
        {
            var c = new InMemoryCompiler([new InMemoryCodeUnit("test.Lines", LinesSource)]);
            c.Compile();
            var j = WriteJar(new() { ["test/Lines.class"] = c.GetClassBytes("test.Lines") });

            var (ret, _) = await ImportWithDiagnosticsAsync(j, options.Split(' '));
            ret.Should().Be(0);

            return Path.ChangeExtension(j, ".dll");
        }

        /// <summary>
        /// Reads the methods of a class that has no two methods with the same name.
        /// </summary>
        /// <param name="md"></param>
        /// <param name="className"></param>
        /// <returns></returns>
        static Dictionary<string, MethodDefinitionHandle> ReadMethods(MetadataReader md, string className)
        {
            return md.TypeDefinitions
                .Select(md.GetTypeDefinition)
                .Single(i => md.GetString(i.Name) == className)
                .GetMethods()
                .ToDictionary(i => md.GetString(md.GetMethodDefinition(i).Name));
        }

        /// <summary>
        /// Reads the line number that a method has at an offset in Java's stack traces.
        /// </summary>
        /// <param name="md"></param>
        /// <param name="handle"></param>
        /// <param name="offset"></param>
        /// <returns>The line number, or -1 if there is none for the offset.</returns>
        static int ReadLineNumber(MetadataReader md, MethodDefinitionHandle handle, int offset)
        {
            // IKVM.Runtime has a class of the same name, so the code can't use it directly
            var type = typeof(ImportTool).Assembly.GetType("IKVM.Attributes.LineNumberTableAttribute", true);

            foreach (var attribute in md.GetMethodDefinition(handle).GetCustomAttributes().Select(md.GetCustomAttribute))
            {
                var constructor = md.GetMemberReference((MemberReferenceHandle)attribute.Constructor);
                if (md.GetString(md.GetTypeReference((TypeReferenceHandle)constructor.Parent).Name) != type.Name)
                    continue;

                // the argument is a single line or an array, and has two bytes in front of it and behind it
                var value = md.GetBlobReader(attribute.Value);
                value.ReadUInt16();
                object argument = value.Length == 6 ? value.ReadUInt16() : value.ReadBytes(value.ReadInt32());
                return (int)type.GetMethod("GetLineNumber").Invoke(Activator.CreateInstance(type, argument), [offset]);
            }

            throw new InvalidOperationException("The method has no line numbers.");
        }

        /// <summary>
        /// Reads the names of the branch instructions of every method of a class. The methods must not have a switch.
        /// </summary>
        /// <param name="path"></param>
        /// <param name="className"></param>
        /// <returns></returns>
        static Dictionary<string, List<string>> ReadBranches(string path, string className)
        {
            using var pe = new PEReader(File.OpenRead(path));
            var md = pe.GetMetadataReader();

            return ReadMethods(md, className).ToDictionary(
                method => method.Key,
                method => ReadInstructions(pe, md.GetMethodDefinition(method.Value))
                    .Where(i => i.OpCode.OperandType is OperandType.InlineBrTarget or OperandType.ShortInlineBrTarget)
                    .Select(i => i.OpCode.Name)
                    .ToList());
        }

        /// <summary>
        /// Reads the offsets of the <c>nop</c> instructions of a method. The method must not have a switch.
        /// </summary>
        /// <param name="pe"></param>
        /// <param name="method"></param>
        /// <returns></returns>
        static List<int> ReadNops(PEReader pe, MethodDefinition method)
        {
            return ReadInstructions(pe, method).Where(i => i.OpCode == OpCodes.Nop).Select(i => i.Offset).ToList();
        }

        /// <summary>
        /// Reads the instructions of a method. The method must not have a switch.
        /// </summary>
        /// <param name="pe"></param>
        /// <param name="method"></param>
        /// <returns>The instructions, with the operand of those that have one of one or four bytes.</returns>
        static List<(int Offset, OpCode OpCode, int Operand)> ReadInstructions(PEReader pe, MethodDefinition method)
        {
            var opcodes = typeof(OpCodes).GetFields().Select(i => (OpCode)i.GetValue(null)).ToDictionary(i => i.Value);
            var instructions = new List<(int Offset, OpCode OpCode, int Operand)>();
            var il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();

            while (il.RemainingBytes > 0)
            {
                int offset = il.Offset;
                int value = il.ReadByte();
                if (value == 0xFE)
                    value = 0xFE00 | il.ReadByte();

                var opcode = opcodes[unchecked((short)value)];
                int operand = 0;
                switch (opcode.OperandType)
                {
                    case OperandType.InlineNone:
                        break;
                    case OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar:
                        operand = il.ReadSByte();
                        break;
                    case OperandType.InlineVar:
                        il.Offset += 2;
                        break;
                    case OperandType.InlineI8 or OperandType.InlineR:
                        il.Offset += 8;
                        break;
                    default:
                        operand = il.ReadInt32();
                        break;
                }

                instructions.Add((offset, opcode, operand));
            }

            return instructions;
        }

        /// <summary>
        /// Builds an empty public class with the given class file major version.
        /// </summary>
        /// <param name="major"></param>
        /// <param name="name"></param>
        /// <returns></returns>
        static byte[] BuildClass(ushort major, string name)
        {
            var builder = new ClassFileBuilder(new ClassFormatVersion(major, 0), AccessFlag.Public | AccessFlag.Super, name, "java/lang/Object");
            var buffer = new IKVM.ByteCode.Buffers.BlobBuilder();
            builder.Serialize(buffer);
            return buffer.ToArray();
        }

        /// <summary>
        /// Writes a jar with the given entries to a temporary location.
        /// </summary>
        /// <param name="entries"></param>
        /// <returns></returns>
        static string WriteJar(Dictionary<string, byte[]> entries)
        {
            var j = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n") + ".jar");

            using (var zip = new ZipArchive(File.Create(j), ZipArchiveMode.Create))
                foreach (var kvp in entries)
                    using (var s = zip.CreateEntry(kvp.Key).Open())
                        s.Write(kvp.Value, 0, kvp.Value.Length);

            return j;
        }

        /// <summary>
        /// Imports the given jar with the given additional options and returns the exit code and the diagnostics that were
        /// reported. The assembly is written next to the jar.
        /// </summary>
        /// <param name="jar"></param>
        /// <param name="options"></param>
        /// <returns></returns>
        static async Task<(int, List<(int Id, string[] Args)>)> ImportWithDiagnosticsAsync(string jar, params string[] options)
        {
            var ikvmLibs = Path.Combine(TESTBASE, "lib", "net8.0");
            var libPaths = DotNetSdkUtil.GetPathToReferenceAssemblies("net8.0", ".NET", "8.0");

            var asm = Path.ChangeExtension(jar, ".dll");
            var log = Path.ChangeExtension(jar, ".log");
            var args = new List<string>();
            foreach (var i in libPaths)
                args.Add($"-lib:{i}");
            foreach (var dll in Directory.GetFiles(ikvmLibs, "*.dll"))
                args.Add($"-reference:{dll}");

            args.Add($"-runtime:{Path.Combine(ikvmLibs, "IKVM.Runtime.dll")}");
            args.Add("-nostdlib");
            args.Add($"-log:json,file={log}");
            args.AddRange(options);
            args.Add($"-out:{asm}");
            args.Add(jar);

            var ret = await ImportTool.InvokeAsync(args.ToArray(), CancellationToken.None);

            var diagnostics = new List<(int Id, string[] Args)>();
            foreach (var line in File.ReadAllLines(log))
            {
                if (string.IsNullOrWhiteSpace(line))
                    continue;

                using var json = JsonDocument.Parse(line);
                var id = json.RootElement.GetProperty("id").GetInt32();
                var a = json.RootElement.GetProperty("args").EnumerateArray().Select(i => i.ToString()).ToArray();
                diagnostics.Add((id, a));
            }

            return (ret, diagnostics);
        }

        /// <summary>
        /// Imports <see cref="GreeterLibrary"/>. Returns the path of the assembly.
        /// </summary>
        /// <param name="changes">Classes that replace those of the same name.</param>
        /// <returns></returns>
        static async Task<string> ImportGreeterLibraryAsync(params InMemoryCodeUnit[] changes)
        {
            var library = GreeterLibrary.Where(i => changes.All(j => j.Name != i.Name)).Concat(changes).ToArray();
            var c = new InMemoryCompiler(library);
            c.Compile();

            var j = WriteJar(library.ToDictionary(i => i.Name.Replace('.', '/') + ".class", i => c.GetClassBytes(i.Name)));
            var (ret, _) = await ImportWithDiagnosticsAsync(j);
            ret.Should().Be(0);
            return Path.ChangeExtension(j, ".dll");
        }

        /// <summary>
        /// Imports a class 'application.Host' without members of its own, which was compiled with <see cref="GreeterLibrary"/>. Returns the method
        /// 'greet' that the importer has added to it, or <c>null</c>: its attributes, and the interface whose default method it calls.
        /// </summary>
        /// <param name="host">Declaration of the class. In its own assembly it finds a class 'Parent', which implements 'First'.</param>
        /// <param name="library">Path of the library's assembly.</param>
        /// <returns></returns>
        static async Task<(System.Reflection.MethodAttributes Attributes, string Interface)?> ImportGreetAsync(string host, string library)
        {
            var c = new InMemoryCompiler([
                .. GreeterLibrary,
                new("application.Parent", "package application; public class Parent implements library.First { }"),
                new("application.Host", $"package application; import library.*; public {host} {{ }}"),
            ]);
            c.Compile();

            var j = WriteJar(new()
            {
                ["application/Parent.class"] = c.GetClassBytes("application.Parent"),
                ["application/Host.class"] = c.GetClassBytes("application.Host"),
            });

            var (ret, _) = await ImportWithDiagnosticsAsync(j, $"-reference:{library}");
            ret.Should().Be(0);

            using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
            var md = pe.GetMetadataReader();
            var type = md.TypeDefinitions.Select(md.GetTypeDefinition).Single(i => md.GetString(i.Name) == "Host");
            var handle = type.GetMethods().SingleOrDefault(i => md.GetString(md.GetMethodDefinition(i).Name) == "greet");
            if (handle.IsNil)
                return null;

            // the method passes its receiver to the default method, which is static in .NET, or it throws an exception
            var method = md.GetMethodDefinition(handle);
            var il = pe.GetMethodBody(method.RelativeVirtualAddress).GetILReader();
            if (il.ReadByte() != (byte)ILOpCode.Ldarg_0 || il.ReadByte() != (byte)ILOpCode.Call)
                return (method.Attributes, null);

            var called = md.GetMemberReference((MemberReferenceHandle)MetadataTokens.EntityHandle(il.ReadInt32()));
            var declaringType = md.GetTypeReference((TypeReferenceHandle)called.Parent);
            return (method.Attributes, md.GetString(declaringType.Namespace) + "." + md.GetString(declaringType.Name));
        }

        /// <summary>
        /// Writes a jar with a class 'test.Initialized' that has the given members, and a class 'test.Other' that has a
        /// static int field 'y', to a temporary location.
        /// </summary>
        /// <param name="members"></param>
        /// <returns></returns>
        static string CompileInitializedClass(string members)
        {
            var c = new InMemoryCompiler([
                new InMemoryCodeUnit("test.Initialized", $"package test; public class Initialized {{ {members} }}"),
                new InMemoryCodeUnit("test.Other", "package test; public class Other { public static int y; }"),
            ]);
            c.Compile();

            var j = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n") + ".jar");
            c.WriteJar(j);
            return j;
        }

        /// <summary>
        /// Compiles the test class into a jar in a new temporary directory, and adds a plain resource so the embedded
        /// jar carries more than the class list.
        /// </summary>
        /// <returns></returns>
        static string WriteJarWithResource()
        {
            var s = new StreamReader(typeof(IkvmImporterTests).Assembly.GetManifestResourceStream("IKVM.Tools.Importer.Tests.IkvmImporterTests.java")).ReadToEnd();
            var f = new InMemoryCodeUnit("ikvm.tools.importer.tests.IkvmImporterTests", s);
            var c = new InMemoryCompiler([f]);
            c.Compile();
            var d = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n"));
            Directory.CreateDirectory(d);
            var j = Path.Combine(d, "IKVM.Tools.Importer.Tests.Java.jar");
            c.WriteJar(j);

            using (var zip = new ZipArchive(File.Open(j, FileMode.Open), ZipArchiveMode.Update))
            using (var w = new StreamWriter(zip.CreateEntry("ikvm/tools/importer/tests/resource.txt").Open()))
                w.Write("resource");

            return j;
        }

        /// <summary>
        /// Imports the given jar and returns whether .NET is free to choose when the static initializer of the class
        /// 'test.Initialized' runs. That is only right if the initializer has no side effects.
        /// </summary>
        /// <param name="jar"></param>
        /// <param name="options"></param>
        /// <returns></returns>
        static async Task<bool> IsBeforeFieldInitAsync(string jar, params string[] options)
        {
            var (ret, _) = await ImportWithDiagnosticsAsync(jar, options);
            ret.Should().Be(0);

            using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(jar, ".dll")));
            var md = pe.GetMetadataReader();
            var type = md.TypeDefinitions.Select(md.GetTypeDefinition).Single(i => md.GetString(i.Name) == "Initialized");
            return (type.Attributes & System.Reflection.TypeAttributes.BeforeFieldInit) != 0;
        }

        /// <summary>
        /// Imports the given jar into the named subdirectory of the jar's directory and returns the path of the assembly.
        /// Each import writes an assembly of the same name, so that imports can be compared byte for byte.
        /// </summary>
        /// <param name="jar"></param>
        /// <param name="name"></param>
        /// <param name="ikvmFramework"></param>
        /// <param name="targetFramework"></param>
        /// <param name="targetFrameworkIdentifier"></param>
        /// <param name="targetFrameworkVersion"></param>
        /// <param name="extraArgs"></param>
        /// <returns></returns>
        static async Task<string> ImportIntoDirectoryAsync(string jar, string name, string ikvmFramework, string targetFramework, string targetFrameworkIdentifier, string targetFrameworkVersion, params string[] extraArgs)
        {
            var ikvmLibs = Path.Combine(TESTBASE, "lib", ikvmFramework);
            var libPaths = DotNetSdkUtil.GetPathToReferenceAssemblies(targetFramework, targetFrameworkIdentifier, targetFrameworkVersion);

            var asm = Path.Combine(Path.GetDirectoryName(jar), name, "IKVM.Tools.Importer.Tests.Java.dll");
            Directory.CreateDirectory(Path.GetDirectoryName(asm));

            var args = new List<string>();
            foreach (var i in libPaths)
                args.Add($"-lib:{i}");
            foreach (var dll in Directory.GetFiles(ikvmLibs, "*.dll"))
                args.Add($"-reference:{dll}");

            args.Add($"-runtime:{Path.Combine(ikvmLibs, "IKVM.Runtime.dll")}");
            args.Add("-nostdlib");
            args.AddRange(extraArgs);
            args.Add("-assembly:IKVM.Tools.Importer.Tests.Java");
            args.Add($"-out:{asm}");
            args.Add(jar);

            var ret = await ImportTool.InvokeAsync(args.ToArray(), CancellationToken.None);
            ret.Should().Be(0);
            File.Exists(asm).Should().BeTrue();
            return asm;
        }

        /// <summary>
        /// Reads the module version id of the given assembly.
        /// </summary>
        /// <param name="path"></param>
        /// <returns></returns>
        static Guid ReadModuleVersionId(string path)
        {
            using var pe = new PEReader(File.OpenRead(path));
            var md = pe.GetMetadataReader();
            return md.GetGuid(md.GetModuleDefinition().Mvid);
        }

        /// <summary>
        /// Reads the entries of each jar embedded as a manifest resource in the given assembly.
        /// </summary>
        /// <param name="path"></param>
        /// <returns></returns>
        static List<ZipArchiveEntry> ReadEmbeddedJarEntries(string path)
        {
            using var pe = new PEReader(File.OpenRead(path));
            var md = pe.GetMetadataReader();
            var resources = pe.GetSectionData(pe.PEHeaders.CorHeader.ResourcesDirectory.RelativeVirtualAddress);

            var entries = new List<ZipArchiveEntry>();
            foreach (var handle in md.ManifestResources)
            {
                var resource = md.GetManifestResource(handle);
                if (md.GetString(resource.Name).EndsWith(".jar") == false)
                    continue;

                var reader = resources.GetReader((int)resource.Offset, resources.Length - (int)resource.Offset);
                var data = reader.ReadBytes(reader.ReadInt32());
                entries.AddRange(new ZipArchive(new MemoryStream(data), ZipArchiveMode.Read).Entries);
            }

            entries.Should().NotBeEmpty();
            return entries;
        }

    }

}
