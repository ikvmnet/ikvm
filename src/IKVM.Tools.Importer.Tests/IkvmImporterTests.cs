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

namespace IKVM.Tools.Importer.Tests
{

    [TestClass]
    public class IkvmImporterTests
    {

        static readonly string TESTBASE = Path.GetDirectoryName(typeof(IkvmImporterTests).Assembly.Location);

        [TestMethod]
        [DataRow("net472", "net472", ".NETFramework", "4.7.2")]
        [DataRow("net472", "net481", ".NETFramework", "4.8.1")]
        [DataRow("net6.0", "net6.0", ".NET", "6.0")]
        [DataRow("net6.0", "net7.0", ".NET", "7.0")]
        [DataRow("net6.0", "net8.0", ".NET", "8.0")]
        [DataRow("net6.0", "net10.0", ".NET", "10.0")]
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

        /// <summary>
        /// javac puts the query for the assertion status of an interface into the same class as the table for a switch over an enum, and fills that table
        /// first. A class can also ask for its status itself.
        /// </summary>
        /// <param name="options"></param>
        [TestMethod]
        [DataRow(new string[0])]
        [DataRow(new[] { "-compiler2" })]
        public async Task AssertionStatusIsOnlyAskedWithAssertions(string[] options)
        {
            var j = CompileInitializedClass("""
                interface Checked { default void check(int i) { assert i > 0; } }
                static int number(Thread.State state) { switch (state) { case NEW: return 1; default: return 0; } }
                static boolean isChecked() { return Initialized.class.desiredAssertionStatus(); }
                """);

            async Task<bool> AsksForStatusAsync(params string[] more)
            {
                var (ret, _) = await ImportWithDiagnosticsAsync(j, [.. options, .. more]);
                ret.Should().Be(0);

                using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
                var md = pe.GetMetadataReader();
                return md.MemberReferences.Any(i => md.GetString(md.GetMemberReference(i).Name) == "desiredAssertionStatus");
            }

            (await AsksForStatusAsync()).Should().BeTrue();
            (await AsksForStatusAsync("-removeassertions")).Should().BeFalse();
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

        [TestMethod]
        public async Task DeterministicImportCanBeTurnedOff()
        {
            var j = WriteJarWithResource();
            var a = await ImportIntoDirectoryAsync(j, "a", "net8.0", "net8.0", ".NET", "8.0", "-deterministic:false");
            var b = await ImportIntoDirectoryAsync(j, "b", "net8.0", "net8.0", ".NET", "8.0", "-deterministic:false");

            // a non-deterministic image gets a random module version id
            ReadModuleVersionId(b).Should().NotBe(ReadModuleVersionId(a));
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

        [TestMethod]
        public async Task SecondCompilerIsOnlyUsedWithItsOption()
        {
            // javac writes the code of the finally block twice. The first compiler makes one block of it again, the second one doesn't
            var j = CompileInitializedClass("static int x; static int f() { try { return x; } finally { x = 1; } }");

            async Task<ExceptionRegionKind> ImportAsync(params string[] options)
            {
                var (ret, diagnostics) = await ImportWithDiagnosticsAsync(j, options);
                ret.Should().Be(0);
                diagnostics.Should().BeEmpty();

                using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
                var md = pe.GetMetadataReader();
                var method = md.MethodDefinitions.Select(md.GetMethodDefinition).Single(i => md.GetString(i.Name) == "f");
                return pe.GetMethodBody(method.RelativeVirtualAddress).ExceptionRegions.Single().Kind;
            }

            (await ImportAsync()).Should().Be(ExceptionRegionKind.Finally);
            (await ImportAsync("-compiler2")).Should().Be(ExceptionRegionKind.Fault);
        }

        [TestMethod]
        [DataRow(new string[0])]
        [DataRow(new[] { "-compiler2" })]
        public async Task EmptyHandlerHasRoomForException(string[] options)
        {
            var j = CompileInitializedClass("static void g() throws InterruptedException { } static void f() { try { g(); } catch (InterruptedException e) { } }");
            var (ret, _) = await ImportWithDiagnosticsAsync(j, options);
            ret.Should().Be(0);

            using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
            var md = pe.GetMetadataReader();
            var method = md.MethodDefinitions.Select(md.GetMethodDefinition).Single(i => md.GetString(i.Name) == "f");
            pe.GetMethodBody(method.RelativeVirtualAddress).MaxStack.Should().BeGreaterThan(0);
        }

        [TestMethod]
        [DataRow(new string[0])]
        [DataRow(new[] { "-compiler2" })]
        public async Task CallsAreReplacedByMapXml(string[] options)
        {
            // the instruction names Derived, although the method is declared by Base
            var c = new InMemoryCompiler([new InMemoryCodeUnit("test.Calls", """
                package test;
                public class Calls {
                    static class Base { static String inherited() { return ""; } }
                    static class Derived extends Base { }
                    static Object call() { return Derived.inherited(); }
                    static Object create() { return new Derived(); }
                }
                """)]);
            c.Compile();
            var j = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n") + ".jar");
            c.WriteJar(j);

            var map = Path.ChangeExtension(j, ".xml");
            File.WriteAllText(map, """
                <root xmlns="http://ikvm.net/schemas/mapxml">
                    <assembly>
                        <class name="test.Calls">
                            <method name="call" sig="()Ljava.lang.Object;">
                                <replace-method-call class="test.Calls$Derived" name="inherited" sig="()Ljava.lang.String;">
                                    <code><ldstr value="instead of the call" /></code>
                                </replace-method-call>
                            </method>
                            <method name="create" sig="()Ljava.lang.Object;">
                                <replace-method-call class="test.Calls$Derived" name="&lt;init&gt;" sig="()V">
                                    <code><ldstr value="instead of the object" /></code>
                                </replace-method-call>
                            </method>
                        </class>
                    </assembly>
                </root>
                """);

            var (ret, _) = await ImportWithDiagnosticsAsync(j, [$"-remap:{map}", .. options]);
            ret.Should().Be(0);

            using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
            var md = pe.GetMetadataReader();
            var strings = new List<string>();
            for (var i = MetadataTokens.UserStringHandle(1); i.IsNil == false; i = md.GetNextHandle(i))
                strings.Add(md.GetUserString(i));

            strings.Should().Contain("instead of the call").And.Contain("instead of the object");
        }

        [TestMethod]
        [DataRow(new string[0])]
        [DataRow(new[] { "-compiler2" })]
        public async Task BodyOfMapXmlCanEndWithExceptionBlock(string[] options)
        {
            var j = CompileInitializedClass("static void f() { }");
            var map = Path.ChangeExtension(j, ".xml");
            File.WriteAllText(map, """
                <root xmlns="http://ikvm.net/schemas/mapxml">
                    <assembly>
                        <class name="test.Initialized">
                            <method name="f" sig="()V">
                                <body>
                                    <exceptionBlock>
                                        <try><ldnull /><throw /></try>
                                        <catch class="java.lang.RuntimeException"><throw /></catch>
                                    </exceptionBlock>
                                </body>
                            </method>
                        </class>
                    </assembly>
                </root>
                """);

            var (ret, _) = await ImportWithDiagnosticsAsync(j, [$"-remap:{map}", .. options]);
            ret.Should().Be(0);

            // the block is left with a branch to the place after it, so something has to be there
            using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
            var md = pe.GetMetadataReader();
            var method = md.MethodDefinitions.Select(md.GetMethodDefinition).Single(i => md.GetString(i.Name) == "f");
            var body = pe.GetMethodBody(method.RelativeVirtualAddress);
            var region = body.ExceptionRegions.Single();
            body.GetILReader().Length.Should().BeGreaterThan(region.HandlerOffset + region.HandlerLength);
        }

        [TestMethod]
        [DataRow(new string[0])]
        [DataRow(new[] { "-compiler2" })]
        public async Task StaticInitializerThatReturnsIntIsOnlyReported(string[] options)
        {
            var builder = new ClassFileBuilder(new ClassFormatVersion(49, 0), AccessFlag.Public | AccessFlag.Super, "test/BadInitializer", "java/lang/Object");
            var code = new IKVM.ByteCode.Buffers.BlobBuilder();
            new CodeBuilder(code).Iconst0().Ireturn();
            builder.AddMethod(AccessFlag.Static, "<clinit>", "()V", new AttributeTableBuilder(builder.Constants).Code(1, 0, code, e => { }, null));

            var buffer = new IKVM.ByteCode.Buffers.BlobBuilder();
            builder.Serialize(buffer);

            // the static initializer is verified once before the method exists
            var (ret, diagnostics) = await ImportWithDiagnosticsAsync(WriteJar(new() { ["test/BadInitializer.class"] = buffer.ToArray() }), options);
            ret.Should().Be(0);
            diagnostics.Should().ContainSingle(i => i.Id == 119).Which.Args.Should().Contain("test.BadInitializer.<clinit>()V");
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

        /// <summary>
        /// Where a debugger can stop, the Portable PDB shows the variables that are in scope there, and no others.
        /// </summary>
        /// <param name="options"></param>
        [TestMethod]
        [DataRow(new string[0])]
        [DataRow(new[] { "-compiler2" })]
        [DataRow(new[] { "-compiler2", "-optimize" })]
        public async Task SymbolsShowVariablesThatAreInScope(string[] options)
        {
            // The comments name the variables that are in scope where the code of the line starts. With the first compiler, the scope of the exception
            // already begins where it is stored in its variable.
            var source = """
                package test;

                public class Variables {

                    // value is assigned on two paths, and the second time in the scope of e, which ends first
                    static Integer overlapping(String s) {
                        Integer value;
                        try {
                            value = Integer.valueOf(s);
                        } catch (NumberFormatException e) { // (e)
                            value = null; // e
                            System.err.println(e); // e value
                        } // value
                        return value; // value
                    }

                    // the finally block is repeated for every way out of the try block
                    static int repeated(int a) {
                        try {
                            if (a > 0)
                                return a;
                            a++;
                        } finally {
                            int n = a;
                            System.err.println(n); // n
                        }
                        return a;
                    }

                }
                """;

            var c = new InMemoryCompiler([new InMemoryCodeUnit("test.Variables", source)]);
            c.Compile();
            var j = WriteJar(new() { ["test/Variables.class"] = c.GetClassBytes("test.Variables") });
            var (ret, _) = await ImportWithDiagnosticsAsync(j, ["-debug:portable", .. options]);
            ret.Should().Be(0);

            using var provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(j, ".pdb")));
            var pdb = provider.GetMetadataReader();
            var lines = source.Split('\n');
            var stops = 0;
            foreach (var method in pdb.MethodDebugInformation)
            {
                foreach (var point in pdb.GetMethodDebugInformation(method).GetSequencePoints())
                {
                    var shown = pdb.GetLocalScopes(method)
                        .Select(pdb.GetLocalScope)
                        .Where(i => i.StartOffset <= point.Offset && point.Offset < i.EndOffset)
                        .SelectMany(i => i.GetLocalVariables())
                        .Select(i => pdb.GetString(pdb.GetLocalVariable(i).Name))
                        .OrderBy(i => i, StringComparer.Ordinal);

                    var line = lines[point.StartLine - 1];
                    var inScope = line.Contains("//") ? line.Substring(line.IndexOf("//") + 2).Trim() : "";
                    inScope = options.Contains("-compiler2") ? inScope.Replace("(e)", "") : inScope.Trim('(', ')');
                    string.Join(" ", shown).Should().Be(inScope, "that is in scope at offset {0}, line {1}: {2}", point.Offset, point.StartLine, line.Trim());
                    stops++;
                }
            }

            stops.Should().BeGreaterThan(20);
        }

        /// <summary>
        /// In code for debugging each line begins with a nop, at which a debugger can stop. Optimized code has none, but the same lines.
        /// </summary>
        /// <param name="options"></param>
        /// <param name="nops">The number of nops.</param>
        [TestMethod]
        [DataRow(new string[0], 3)]
        [DataRow(new[] { "-optimize" }, 0)]
        public async Task OnlyCodeForDebuggingHasNops(string[] options, int nops)
        {
            var j = CompileInitializedClass("""
                static int f(int x, int y) {
                    y++;
                    y *= x;
                    return y;
                }
                """);
            var (ret, _) = await ImportWithDiagnosticsAsync(j, ["-compiler2", "-debug:portable", .. options]);
            ret.Should().Be(0);

            using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
            var md = pe.GetMetadataReader();
            var method = md.MethodDefinitions.Single(i => md.GetString(md.GetMethodDefinition(i).Name) == "f");

            // 0 is the opcode of nop, and none of the operands here has such a byte
            pe.GetMethodBody(md.GetMethodDefinition(method).RelativeVirtualAddress).GetILBytes().Count(i => i == 0).Should().Be(nops);

            using var provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(j, ".pdb")));
            provider.GetMetadataReader().GetMethodDebugInformation(method).GetSequencePoints().Select(i => i.StartLine).Should().Equal(2, 3, 4);
        }

        /// <summary>
        /// Java's stack traces and a debugger find the same line for an instruction. The branches before it have become shorter meanwhile.
        /// </summary>
        /// <param name="options"></param>
        [TestMethod]
        [DataRow(new string[0])]
        [DataRow(new[] { "-optimize" })]
        public async Task LineNumberTableHasTheLinesOfTheSymbols(string[] options)
        {
            var j = CompileInitializedClass("""
                static int f(int x) {
                    for (int i = 0; i < x; i++)
                        if (i % 3 == 1)
                            x -= y();
                    return x;
                }
                static int y() { return 1; }
                """);
            var (ret, _) = await ImportWithDiagnosticsAsync(j, ["-compiler2", "-debug:portable", .. options]);
            ret.Should().Be(0);

            using var pe = new PEReader(File.OpenRead(Path.ChangeExtension(j, ".dll")));
            var md = pe.GetMetadataReader();
            var method = md.MethodDefinitions.Single(i => md.GetString(md.GetMethodDefinition(i).Name) == "f");

            // the value of the only attribute with an array: two bytes, the length of the array, and the array
            var value = md.GetMethodDefinition(method).GetCustomAttributes().Select(i => md.GetBlobReader(md.GetCustomAttribute(i).Value)).Single(i => i.Length > 8);
            value.ReadUInt16();

            // ikvmc has a copy of this class, too, so the C# compiler can't tell which one is meant
            var type = Type.GetType("IKVM.Attributes.LineNumberTableAttribute, IKVM.Runtime", true);
            var table = Activator.CreateInstance(type, [value.ReadBytes(value.ReadInt32())]);

            using var provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(j, ".pdb")));
            var points = provider.GetMetadataReader().GetMethodDebugInformation(method).GetSequencePoints().ToList();
            points.Select(i => i.StartLine).Should().Equal(2, 3, 4, 2, 5);
            points.Select(i => (int)type.GetMethod("GetLineNumber").Invoke(table, [i.Offset])).Should().Equal(points.Select(i => i.StartLine));
        }

        /// <summary>
        /// The class file has no line for the beginning of the method, as kotlinc writes it. Visual Studio can only step into a method if its first instruction
        /// has one, in optimized code, too.
        /// </summary>
        /// <param name="options"></param>
        [TestMethod]
        [DataRow(new string[0])]
        [DataRow(new[] { "-optimize" })]
        public async Task FirstInstructionHasLine(string[] options)
        {
            var builder = new ClassFileBuilder(new ClassFormatVersion(49, 0), AccessFlag.Public | AccessFlag.Super, "test/FirstLine", "java/lang/Object");
            var code = new IKVM.ByteCode.Buffers.BlobBuilder();
            new CodeBuilder(code).Iload0().Istore0().Iload0().Ireturn();
            builder.AddMethod(AccessFlag.Static, "f", "(I)I", new AttributeTableBuilder(builder.Constants).Code(1, 1, code, e => { }, new AttributeTableBuilder(builder.Constants).LineNumberTable(e => e.LineNumber(2, 10))));
            builder.Attributes.SourceFile("FirstLine.kt");

            var buffer = new IKVM.ByteCode.Buffers.BlobBuilder();
            builder.Serialize(buffer);
            var j = WriteJar(new() { ["test/FirstLine.class"] = buffer.ToArray() });
            var (ret, _) = await ImportWithDiagnosticsAsync(j, ["-compiler2", "-debug:portable", .. options]);
            ret.Should().Be(0);

            using var provider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.ChangeExtension(j, ".pdb")));
            var pdb = provider.GetMetadataReader();
            var points = pdb.MethodDebugInformation.SelectMany(i => pdb.GetMethodDebugInformation(i).GetSequencePoints()).ToList();
            points.Select(i => i.StartLine).Should().Equal(10, 10);
            points[0].Offset.Should().Be(0);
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
