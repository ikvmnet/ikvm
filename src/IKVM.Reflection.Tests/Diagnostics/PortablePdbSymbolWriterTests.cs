using System;
using System.Collections.Immutable;
using System.Diagnostics.SymbolStore;
using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

using FluentAssertions;

using IKVM.Reflection.Diagnostics;
using IKVM.Reflection.Emit;

using Xunit;

namespace IKVM.Reflection.Tests.Diagnostics
{

    /// <summary>
    /// Tests for <see cref="PortablePdbSymbolWriter"/>.
    /// </summary>
    public class PortablePdbSymbolWriterTests
    {

        /// <summary>
        /// Checks that methods with sequence points get debug information holding those sequence points and naming the
        /// same local signature as their body, or none for a method without locals.
        /// </summary>
        /// <param name="tfm">The target framework whose reference assemblies are loaded.</param>
        [Theory]
        [MemberData(nameof(FrameworkSpec.GetFrameworkTestData), MemberType = typeof(FrameworkSpec))]
        public void CanWriteSequencePoints(string tfm)
        {
            using var u = TestUniverse.Create(tfm);
            u.Universe.SetSymbolWriterFactory(module => new PortablePdbSymbolWriter(module));

            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", true);
            var document = module.DefineDocument("Test.java", Guid.Empty, Guid.Empty, Guid.Empty);
            var type = module.DefineType("Type", TypeAttributes.Public);

            var without = type.DefineMethod("Without", MethodAttributes.Public | MethodAttributes.Static, null, Type.EmptyTypes);
            var il = without.GetILGenerator();
            il.MarkSequencePoint(document, 1, 1, 1, 10);
            il.Emit(OpCodes.Ret);

            var with = type.DefineMethod("With", MethodAttributes.Public | MethodAttributes.Static, null, Type.EmptyTypes);
            il = with.GetILGenerator();
            var local = il.DeclareLocal(u.Import(typeof(int)));
            il.MarkSequencePoint(document, 2, 1, 2, 10);
            il.Emit(OpCodes.Ldc_I4_1);
            il.Emit(OpCodes.Stloc, local);
            il.MarkSequencePoint(document, 3, 1, 3, 10);
            il.Emit(OpCodes.Ret);

            type.CreateType();
            assembly.Save("Test.dll");
            u.Verify("Test.dll");

            using var pe = new PEReader(File.OpenRead(Path.Combine(u.TempPath, "Test.dll")));
            var md = pe.GetMetadataReader();
            using var pdbProvider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.Combine(u.TempPath, "Test.pdb")));
            var pdb = pdbProvider.GetMetadataReader();

            // checks the debug information of the named method against its body
            void Check(string name, int sequencePoints)
            {
                var handle = md.MethodDefinitions.Single(i => md.GetString(md.GetMethodDefinition(i).Name) == name);
                var body = pe.GetMethodBody(md.GetMethodDefinition(handle).RelativeVirtualAddress);
                var info = pdb.GetMethodDebugInformation(handle);
                info.LocalSignature.Should().Be(body.LocalSignature);
                info.GetSequencePoints().Should().HaveCount(sequencePoints);
            }

            Check("Without", 1);
            Check("With", 2);
        }

        /// <summary>
        /// Checks that symbols defined out of order are written in the order that a Portable PDB requires: sequence points
        /// by offset, scopes by start offset and then the longest first, and locals by slot.
        /// </summary>
        [Fact]
        public void SortsSymbolsDefinedOutOfOrder()
        {
            using var u = TestUniverse.Create(Fixture.HostTargetFramework);
            var writer = new PortablePdbSymbolWriter(u.DefineAssembly().DefineDynamicModule("Test", "Test.dll", false));
            var document = writer.DefineDocument("Test.java", Guid.Empty, Guid.Empty, Guid.Empty);
            var other = writer.DefineDocument("Other.java", Guid.Empty, Guid.Empty, Guid.Empty);

            writer.OpenMethod(new SymbolToken(0x06000001));
            writer.DefineSequencePoints(document, [8, 0], [3, 1], [1, 1], [3, 1], [9, 9]);
            writer.DefineSequencePoints(other, [4], [2], [1], [2], [9]);
            writer.OpenScope(6);
            writer.DefineLocalVariable("c", default, [], SymAddressKind.ILOffset, 2, 0, 0, 0, 0);
            writer.DefineLocalVariable("b", default, [], SymAddressKind.ILOffset, 1, 0, 0, 0, 0);
            writer.CloseScope(9);
            writer.OpenScope(0);
            writer.CloseScope(2);
            writer.OpenScope(0);
            writer.CloseScope(5);
            writer.CloseMethod();

            // a method whose sequence points are in order already, but in two documents as well
            writer.OpenMethod(new SymbolToken(0x06000002));
            writer.DefineSequencePoints(document, [0], [4], [1], [4], [9]);
            writer.DefineSequencePoints(other, [2], [5], [1], [5], [9]);
            writer.CloseMethod();

            using var pdbProvider = WritePdb(writer);
            var pdb = pdbProvider.GetMetadataReader();

            (int, int, string)[] SequencePoints(int method) => pdb.GetMethodDebugInformation(MetadataTokens.MethodDefinitionHandle(method)).GetSequencePoints().Select(i => (i.Offset, i.StartLine, pdb.GetString(pdb.GetDocument(i.Document).Name))).ToArray();
            SequencePoints(1).Should().Equal((0, 1, "Test.java"), (4, 2, "Other.java"), (8, 3, "Test.java"));
            SequencePoints(2).Should().Equal((0, 4, "Test.java"), (2, 5, "Other.java"));
            pdb.LocalScopes.Select(pdb.GetLocalScope).Select(i => (i.StartOffset, i.EndOffset)).Should().Equal((0, 5), (0, 2), (6, 9));
            pdb.LocalVariables.Select(pdb.GetLocalVariable).Select(i => (pdb.GetString(i.Name), i.Index)).Should().Equal(("b", 1), ("c", 2));
        }

        /// <summary>
        /// Each local scope lists exactly its own variables, including a scope that declares none followed by one
        /// that does, which is where a nil variable list would make readers attribute the wrong rows.
        /// </summary>
        /// <param name="tfm">The target framework whose reference assemblies the universe loads.</param>
        [Theory]
        [MemberData(nameof(FrameworkSpec.GetFrameworkTestData), MemberType = typeof(FrameworkSpec))]
        public void CanWriteLocalScopes(string tfm)
        {
            using var u = TestUniverse.Create(tfm);
            u.Universe.SetSymbolWriterFactory(module => new PortablePdbSymbolWriter(module));

            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", true);
            var document = module.DefineDocument("Test.java", Guid.Empty, Guid.Empty, Guid.Empty);
            var type = module.DefineType("Type", TypeAttributes.Public);
            var int32 = u.Import(typeof(int));

            // an outer scope with a local, holding an inner scope without one, which is not written
            var first = type.DefineMethod("First", MethodAttributes.Public | MethodAttributes.Static, null, Type.EmptyTypes);
            var il = first.GetILGenerator();
            il.BeginScope();
            var a = il.DeclareLocal(int32);
            a.SetLocalSymInfo("a");
            il.MarkSequencePoint(document, 1, 1, 1, 10);
            il.Emit(OpCodes.Ldc_I4_1);
            il.Emit(OpCodes.Stloc, a);
            il.BeginScope();
            il.Emit(OpCodes.Nop);
            il.EndScope();
            il.EndScope();
            il.Emit(OpCodes.Ret);

            // a method whose scope has two locals, written after the scope without any
            var second = type.DefineMethod("Second", MethodAttributes.Public | MethodAttributes.Static, null, Type.EmptyTypes);
            il = second.GetILGenerator();
            il.BeginScope();
            var b = il.DeclareLocal(int32);
            b.SetLocalSymInfo("b");
            var c = il.DeclareLocal(int32);
            c.SetLocalSymInfo("c");
            il.MarkSequencePoint(document, 2, 1, 2, 10);
            il.Emit(OpCodes.Ldc_I4_2);
            il.Emit(OpCodes.Stloc, b);
            il.Emit(OpCodes.Ldc_I4_3);
            il.Emit(OpCodes.Stloc, c);
            il.EndScope();
            il.Emit(OpCodes.Ret);

            type.CreateType();
            assembly.Save("Test.dll");
            u.Verify("Test.dll");

            using var pe = new PEReader(File.OpenRead(Path.Combine(u.TempPath, "Test.dll")));
            var md = pe.GetMetadataReader();
            using var pdbProvider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.Combine(u.TempPath, "Test.pdb")));
            var pdb = pdbProvider.GetMetadataReader();

            // the variable names of each scope of the named method, outermost first; the first is the root scope the
            // writer adds for the whole method
            string[][] Scopes(string name)
            {
                var handle = md.MethodDefinitions.Single(i => md.GetString(md.GetMethodDefinition(i).Name) == name);
                return pdb.GetLocalScopes(handle)
                    .Select(pdb.GetLocalScope)
                    .Select(s => s.GetLocalVariables().Select(v => pdb.GetString(pdb.GetLocalVariable(v).Name)).ToArray())
                    .ToArray();
            }

            Scopes("First").Should().BeEquivalentTo(new[] { new string[0], new[] { "a" } }, o => o.WithStrictOrdering());
            Scopes("Second").Should().BeEquivalentTo(new[] { new string[0], new[] { "b", "c" } }, o => o.WithStrictOrdering());
        }

        /// <summary>
        /// Checks that a local can have a name in more than one scope. ikvmc writes a variable x like this whose range starts
        /// in that of another variable y and ends after it, because scopes have to be nested.
        /// </summary>
        /// <param name="tfm">The target framework whose reference assemblies the universe loads.</param>
        [Theory]
        [MemberData(nameof(FrameworkSpec.GetFrameworkTestData), MemberType = typeof(FrameworkSpec))]
        public void CanNameLocalInSeveralScopes(string tfm)
        {
            using var u = TestUniverse.Create(tfm);
            u.Universe.SetSymbolWriterFactory(module => new PortablePdbSymbolWriter(module));

            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", true);
            var type = module.DefineType("Type", TypeAttributes.Public);
            var il = type.DefineMethod("Method", MethodAttributes.Public | MethodAttributes.Static, null, Type.EmptyTypes).GetILGenerator();
            var x = il.DeclareLocal(u.Import(typeof(int)));
            var y = il.DeclareLocal(u.Import(typeof(int)));

            // each store takes two bytes
            void Store(LocalBuilder local)
            {
                il.Emit(OpCodes.Ldc_I4_0);
                il.Emit(OpCodes.Stloc, local);
            }

            il.BeginScope();
            Store(y);
            il.BeginScope();
            Store(x);
            x.SetLocalSymInfo("x");
            il.EndScope();
            y.SetLocalSymInfo("y");
            il.EndScope();
            il.BeginScope();
            Store(x);
            x.SetLocalSymInfo("x");
            il.EndScope();
            il.Emit(OpCodes.Ret);

            type.CreateType();
            assembly.Save("Test.dll");
            u.Verify("Test.dll");

            using var pdbProvider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.Combine(u.TempPath, "Test.pdb")));
            var pdb = pdbProvider.GetMetadataReader();
            pdb.GetLocalScopes(MetadataTokens.MethodDefinitionHandle(1))
                .Select(pdb.GetLocalScope)
                .Select(i => (i.StartOffset, i.EndOffset, string.Join(", ", i.GetLocalVariables().Select(pdb.GetLocalVariable).Select(v => pdb.GetString(v.Name) + "@" + v.Index))))
                .Should().Equal((0, 7, ""), (0, 4, "y@1"), (2, 4, "x@0"), (4, 6, "x@0"));
        }

        /// <summary>
        /// Checks that a scope without code has no row, because a Portable PDB has no scopes of length zero. Its variables
        /// go with it, as they are in scope nowhere.
        /// </summary>
        [Fact]
        public void LeavesOutScopesWithoutCode()
        {
            WriteScopes(
                Scope(0, 9, null,
                    Scope(4, 4),
                    Scope(4, 4, "a",
                        Scope(4, 4, "b")),
                    Scope(9, 9, "c")))
                .Should().Equal((0, 9, ""));

            // a method without code has no scope at all
            WriteScopes(Scope(0, 0)).Should().BeEmpty();
        }

        /// <summary>
        /// Checks that a nested scope without variables has no row, but that the scopes nested in it do. The outermost scope
        /// has one either way, because the first scope of a method has to span all of its code.
        /// </summary>
        [Fact]
        public void LeavesOutNestedScopesWithoutVariables()
        {
            WriteScopes(
                Scope(0, 20, null,
                    Scope(0, 20, null,
                        Scope(1, 20, null,
                            Scope(2, 10, "a",
                                Scope(3, 9, null,
                                    Scope(4, 8, "b"))),
                            Scope(11, 14, "c")),
                        Scope(15, 16))))
                .Should().Equal((0, 20, ""), (2, 10, "a"), (4, 8, "b"), (11, 14, "c"));

            WriteScopes(Scope(0, 20)).Should().Equal((0, 20, ""));
        }

        /// <summary>
        /// Checks that scopes next to each other are written in order, each followed by the scopes nested in it. A scope
        /// without code can start where a longer one next to it starts, and one without variables can stand between two
        /// that have some.
        /// </summary>
        [Fact]
        public void WritesSiblingScopesInOrder()
        {
            WriteScopes(
                Scope(0, 30, null,
                    Scope(2, 2),
                    Scope(2, 12, "a",
                        Scope(5, 5, "b"),
                        Scope(5, 9, "c",
                            Scope(6, 8, "d"))),
                    Scope(12, 12),
                    Scope(12, 20, null,
                        Scope(13, 15, "e"),
                        Scope(16, 18, "f")),
                    Scope(20, 25, "g")))
                .Should().Equal((0, 30, ""), (2, 12, "a"), (5, 9, "c"), (6, 8, "d"), (13, 15, "e"), (16, 18, "f"), (20, 25, "g"));
        }

        /// <summary>
        /// Checks that a nested scope which only imports a namespace has a row, and that its import scope is nested in that
        /// of the enclosing scope, also if a scope between them has no row.
        /// </summary>
        [Fact]
        public void WritesScopesWithNamespaceImports()
        {
            using var u = TestUniverse.Create(Fixture.HostTargetFramework);
            var writer = new PortablePdbSymbolWriter(u.DefineAssembly().DefineDynamicModule("Test", "Test.dll", false));

            writer.OpenMethod(new SymbolToken(0x06000001));
            writer.OpenScope(0);
            writer.UsingNamespace("Outer");
            writer.OpenScope(1);
            writer.OpenScope(2);
            writer.UsingNamespace("Inner");
            writer.CloseScope(5);
            writer.CloseScope(6);
            writer.CloseScope(9);
            writer.CloseMethod();

            using var pdbProvider = WritePdb(writer);
            var pdb = pdbProvider.GetMetadataReader();
            var scopes = pdb.LocalScopes.Select(pdb.GetLocalScope).ToArray();
            scopes.Select(i => (i.StartOffset, i.EndOffset)).Should().Equal((0, 9), (2, 5));
            scopes[0].ImportScope.IsNil.Should().BeFalse();
            pdb.GetImportScope(scopes[1].ImportScope).Parent.Should().Be(scopes[0].ImportScope);
        }

        /// <summary>
        /// Defines a scope, with a variable if one is named, and the scopes nested in it.
        /// </summary>
        /// <param name="start">The IL offset at which the scope begins.</param>
        /// <param name="end">The IL offset at which the scope ends.</param>
        /// <param name="variable">The name of the variable, or <see langword="null"/> if the scope declares none.</param>
        /// <param name="nested">The scopes nested in the scope, in the order they are opened.</param>
        static Action<PortablePdbSymbolWriter> Scope(int start, int end, string? variable = null, params Action<PortablePdbSymbolWriter>[] nested) => writer =>
        {
            writer.OpenScope(start);

            if (variable != null)
                writer.DefineLocalVariable(variable, default, [], SymAddressKind.ILOffset, 0, 0, 0, 0, 0);

            foreach (var scope in nested)
                scope(writer);

            writer.CloseScope(end);
        };

        /// <summary>
        /// Writes a method with the given outermost scope, and reads back the range of each scope in the PDB and the names of
        /// its variables.
        /// </summary>
        /// <param name="scope">The outermost scope of the method.</param>
        static (int Start, int End, string Variables)[] WriteScopes(Action<PortablePdbSymbolWriter> scope)
        {
            using var u = TestUniverse.Create(Fixture.HostTargetFramework);
            var writer = new PortablePdbSymbolWriter(u.DefineAssembly().DefineDynamicModule("Test", "Test.dll", false));

            writer.OpenMethod(new SymbolToken(0x06000001));
            scope(writer);
            writer.CloseMethod();

            using var pdbProvider = WritePdb(writer);
            var pdb = pdbProvider.GetMetadataReader();
            return pdb.LocalScopes
                .Select(pdb.GetLocalScope)
                .Select(i => (i.StartOffset, i.EndOffset, string.Join(", ", i.GetLocalVariables().Select(v => pdb.GetString(pdb.GetLocalVariable(v).Name)))))
                .ToArray();
        }

        /// <summary>
        /// Writes the symbols to a Portable PDB for a module with a single type, and opens it.
        /// </summary>
        /// <param name="writer">The writer that holds the symbols.</param>
        static MetadataReaderProvider WritePdb(PortablePdbSymbolWriter writer)
        {
            var metadata = new MetadataBuilder();
            writer.WriteTo(metadata, out _);
            var blob = new BlobBuilder();
            new PortablePdbBuilder(metadata, [1, .. new int[MetadataTokens.TableCount - 1]], default).Serialize(blob);
            return MetadataReaderProvider.FromPortablePdbImage(ImmutableArray.Create(blob.ToArray()));
        }

    }

}
