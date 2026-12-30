using System.IO;
using System.Linq;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

using FluentAssertions;

using IKVM.Reflection.Diagnostics;
using IKVM.Reflection.Emit;

using Xunit;

namespace IKVM.Reflection.Tests.Emit
{

    /// <summary>
    /// Tests for <see cref="ILGenerator"/>.
    /// </summary>
    public class ILGeneratorTests
    {

        /// <summary>
        /// Checks that a try/catch block is written as an exception handling clause with its catch type.
        /// </summary>
        /// <param name="tfm">The target framework whose reference assemblies are loaded.</param>
        [Theory]
        [MemberData(nameof(FrameworkSpec.GetFrameworkTestData), MemberType = typeof(FrameworkSpec))]
        public void CanEmitTryCatch(string tfm)
        {
            using var u = TestUniverse.Create(tfm);

            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", false);
            var type = module.DefineType("Type");
            var method = type.DefineMethod("Exec", MethodAttributes.Public, null, Type.EmptyTypes);
            var il = method.GetILGenerator();
            il.BeginExceptionBlock();
            il.Emit(OpCodes.Nop);
            il.BeginCatchBlock(u.Import(typeof(System.Exception)));
            il.Emit(OpCodes.Nop);
            il.EndExceptionBlock();
            il.Emit(OpCodes.Ret);
            type.CreateType();
            assembly.Save("Test.dll");

            var a = u.VerifyAndLoad("Test.dll");
            var body = a.GetType("Type")!.GetMethod("Exec")!.GetMethodBody()!;
            body.ExceptionHandlingClauses.Should().ContainSingle().Which.CatchType!.FullName.Should().Be("System.Exception");
        }

        /// <summary>
        /// Checks that a <c>calli</c> with a managed calling convention writes a matching stand-alone method
        /// signature.
        /// </summary>
        /// <param name="tfm">The target framework whose reference assemblies are loaded.</param>
        [Theory]
        [MemberData(nameof(FrameworkSpec.GetFrameworkTestData), MemberType = typeof(FrameworkSpec))]
        public void CanEmitManagedCalli(string tfm)
        {
            using var u = TestUniverse.Create(tfm);

            var file = EmitCalli(u, il => il.EmitCalli(OpCodes.Calli, CallingConventions.Standard, u.Import(typeof(int)), [u.Import(typeof(string))], null));
            ReadStandAloneSignatures(file).Should().Equal("default(String) : Int32");
        }

        /// <summary>
        /// Checks that a <c>calli</c> with an unmanaged calling convention writes a matching stand-alone method
        /// signature.
        /// </summary>
        /// <param name="tfm">The target framework whose reference assemblies are loaded.</param>
        [Theory]
        [MemberData(nameof(FrameworkSpec.GetFrameworkTestData), MemberType = typeof(FrameworkSpec))]
        public void CanEmitUnmanagedCalli(string tfm)
        {
            using var u = TestUniverse.Create(tfm);

            var file = EmitCalli(u, il => il.EmitCalli(OpCodes.Calli, System.Runtime.InteropServices.CallingConvention.Cdecl, u.Import(typeof(int)), [u.Import(typeof(int))]));
            ReadStandAloneSignatures(file).Should().Equal("cdecl(Int32) : Int32");
        }

        /// <summary>
        /// Checks that a reference to a method with function pointers in its signature, as the importer makes when it
        /// calls such a .NET method with function pointers enabled, reproduces the signature.
        /// </summary>
        [Fact]
        public void CanEmitCallToMethodWithFunctionPointers()
        {
            using var u = TestUniverse.CreateLikeImporter("net8.0");
            var methods = u.Universe.LoadFile(Fixture.GetAssemblyPath("net8.0")).GetType("IKVM.Reflection.Tests.Fixture.Methods", true)!;
            var target = methods.GetMethod("ManagedFunctionPointer")!;

            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", false);
            var type = module.DefineType("Type");
            var method = type.DefineMethod("Exec", MethodAttributes.Public | MethodAttributes.Static, null, [methods]);
            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4_0);
            il.Emit(OpCodes.Conv_I);
            il.Emit(OpCodes.Callvirt, target);
            il.Emit(OpCodes.Pop);
            il.Emit(OpCodes.Ret);
            type.CreateType();
            assembly.Save("Test.dll");

            using var pe = new PEReader(File.OpenRead(Path.Combine(u.TempPath, "Test.dll")));
            var md = pe.GetMetadataReader();
            var provider = new SignatureNameProvider();
            var signatures = md.MemberReferences.Select(md.GetMemberReference).Where(i => md.GetString(i.Name) == "ManagedFunctionPointer").Select(i => SignatureNameProvider.Format(i.DecodeMethodSignature(provider, null))).ToList();
            signatures.Should().Equal("default(fnptr default(Int32) : Void) : fnptr default(Int32) : Int32");
        }

        /// <summary>
        /// Checks that a method that declares no locals gets no local signature, which the metadata requires to have at
        /// least one element and which would also prevent a tiny method header, and that a method with locals keeps its
        /// signature.
        /// </summary>
        /// <param name="tfm">The target framework whose reference assemblies are loaded.</param>
        [Theory]
        [MemberData(nameof(FrameworkSpec.GetFrameworkTestData), MemberType = typeof(FrameworkSpec))]
        public void EmitsLocalSignatureOnlyForLocals(string tfm)
        {
            using var u = TestUniverse.Create(tfm);

            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", false);
            var type = module.DefineType("Type");
            var without = type.DefineMethod("Without", MethodAttributes.Public | MethodAttributes.Static, null, Type.EmptyTypes);
            without.GetILGenerator().Emit(OpCodes.Ret);
            var with = type.DefineMethod("With", MethodAttributes.Public | MethodAttributes.Static, null, Type.EmptyTypes);
            var il = with.GetILGenerator();
            var local = il.DeclareLocal(u.Import(typeof(int)));
            il.Emit(OpCodes.Ldc_I4_1);
            il.Emit(OpCodes.Stloc, local);
            il.Emit(OpCodes.Ret);
            type.CreateType();
            assembly.Save("Test.dll");
            u.Verify("Test.dll");

            using var pe = new PEReader(File.OpenRead(Path.Combine(u.TempPath, "Test.dll")));
            var md = pe.GetMetadataReader();
            // reads the body of the named method
            MethodBodyBlock Body(string name) => pe.GetMethodBody(md.MethodDefinitions.Select(md.GetMethodDefinition).Single(i => md.GetString(i.Name) == name).RelativeVirtualAddress);
            Body("Without").LocalSignature.IsNil.Should().BeTrue();
            Body("Without").Size.Should().Be(2, "a method without locals fits a tiny header");
            Body("With").LocalSignature.IsNil.Should().BeFalse();
        }

        /// <summary>
        /// Checks that the <c>readonly.</c> prefix is written with its two byte encoding ahead of the <c>ldelema</c> it
        /// applies to.
        /// </summary>
        /// <param name="tfm">The target framework whose reference assemblies are loaded.</param>
        [Theory]
        [MemberData(nameof(FrameworkSpec.GetFrameworkTestData), MemberType = typeof(FrameworkSpec))]
        public void CanEmitReadonlyPrefix(string tfm)
        {
            using var u = TestUniverse.Create(tfm);

            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", false);
            var type = module.DefineType("Type");
            var method = type.DefineMethod("Exec", MethodAttributes.Public | MethodAttributes.Static, u.Import(typeof(object)), [u.Import(typeof(object[]))]);
            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4_0);
            il.Emit(OpCodes.Readonly);
            il.Emit(OpCodes.Ldelema, u.Import(typeof(object)));
            il.Emit(OpCodes.Ldind_Ref);
            il.Emit(OpCodes.Ret);
            type.CreateType();
            assembly.Save("Test.dll");
            u.Verify("Test.dll");

            OpCodes.Readonly.Name.Should().Be("readonly.");
            OpCodes.Readonly.Size.Should().Be(2);

            using var pe = new PEReader(File.OpenRead(Path.Combine(u.TempPath, "Test.dll")));
            var md = pe.GetMetadataReader();
            var body = pe.GetMethodBody(md.MethodDefinitions.Select(md.GetMethodDefinition).Single(i => md.GetString(i.Name) == "Exec").RelativeVirtualAddress);
            var bytes = body.GetILBytes()!;
            bytes.Take(4).Should().Equal(new byte[] { 0x02, 0x16, 0xFE, 0x1E });
            bytes[4].Should().Be(0x8F, "ldelema follows the prefix");
        }

        /// <summary>
        /// Checks that a branch gets the short form exactly if the distance to its target fits into a byte.
        /// </summary>
        /// <param name="distance">The number of bytes from the end of the branch to its target, with the long form.</param>
        /// <param name="isShort">Whether the short form is expected.</param>
        [Theory]
        [InlineData(127, true)]
        [InlineData(128, false)]
        [InlineData(-128, true)]
        [InlineData(-129, false)]
        public void ShortensBranchesToNearTargets(int distance, bool isShort)
        {
            const int LoadSize = 1, LongBranchSize = 5, RemovedSize = 3;

            using var u = TestUniverse.Create(Fixture.HostTargetFramework);

            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", false);
            var type = module.DefineType("Type");
            var method = type.DefineMethod("Exec", MethodAttributes.Public | MethodAttributes.Static, null, [u.Import(typeof(bool))]);
            var il = method.GetILGenerator();
            var target = il.DefineLabel();
            if (distance < 0)
            {
                il.MarkLabel(target);
                for (var i = LoadSize + LongBranchSize; i < -distance; i++)
                    il.Emit(OpCodes.Nop);
            }

            il.Emit(OpCodes.Ldarg_0);
            var branch = il.ILOffset;
            il.Emit(OpCodes.Brtrue, target);
            if (distance > 0)
            {
                for (var i = 0; i < distance; i++)
                    il.Emit(OpCodes.Nop);

                il.MarkLabel(target);
            }

            il.Emit(OpCodes.Ret);
            il.ShortenBranches();
            type.CreateType();
            assembly.Save("Test.dll");
            u.Verify("Test.dll");

            using var pe = new PEReader(File.OpenRead(Path.Combine(u.TempPath, "Test.dll")));
            var bytes = GetMethodBody(pe, "Exec").GetILBytes()!;
            if (isShort)
            {
                bytes[branch].Should().Be((byte)System.Reflection.Emit.OpCodes.Brtrue_S.Value);
                ((sbyte)bytes[branch + 1]).Should().Be((sbyte)(distance < 0 ? distance + RemovedSize : distance));
            }
            else
            {
                bytes[branch].Should().Be((byte)OpCodes.Brtrue.Value);
                System.BitConverter.ToInt32(bytes, branch + 1).Should().Be(distance);
            }
        }

        /// <summary>
        /// Checks that every branch instruction gets its own short form.
        /// </summary>
        [Fact]
        public void ShortensEveryBranchInstruction()
        {
            // IKVM.Reflection only has the long forms of most of them
            (OpCode Long, System.Reflection.Emit.OpCode Short)[] branches =
            [
                (OpCodes.Br, System.Reflection.Emit.OpCodes.Br_S), (OpCodes.Leave, System.Reflection.Emit.OpCodes.Leave_S),
                (OpCodes.Brfalse, System.Reflection.Emit.OpCodes.Brfalse_S), (OpCodes.Brtrue, System.Reflection.Emit.OpCodes.Brtrue_S),
                (OpCodes.Beq, System.Reflection.Emit.OpCodes.Beq_S), (OpCodes.Bne_Un, System.Reflection.Emit.OpCodes.Bne_Un_S),
                (OpCodes.Bge, System.Reflection.Emit.OpCodes.Bge_S), (OpCodes.Bge_Un, System.Reflection.Emit.OpCodes.Bge_Un_S),
                (OpCodes.Bgt, System.Reflection.Emit.OpCodes.Bgt_S), (OpCodes.Bgt_Un, System.Reflection.Emit.OpCodes.Bgt_Un_S),
                (OpCodes.Ble, System.Reflection.Emit.OpCodes.Ble_S), (OpCodes.Ble_Un, System.Reflection.Emit.OpCodes.Ble_Un_S),
                (OpCodes.Blt, System.Reflection.Emit.OpCodes.Blt_S), (OpCodes.Blt_Un, System.Reflection.Emit.OpCodes.Blt_Un_S),
            ];

            using var u = TestUniverse.Create(Fixture.HostTargetFramework);

            var il = u.DefineAssembly().DefineDynamicModule("Test", "Test.dll", false).DefineType("Type").DefineMethod("Exec", MethodAttributes.Static, null, null).GetILGenerator();
            foreach (var branch in branches)
            {
                var next = il.DefineLabel();
                il.Emit(branch.Long, next);
                il.MarkLabel(next);
            }

            il.ShortenBranches();
            il.BakeByteArray().Should().Equal(branches.SelectMany(i => new byte[] { (byte)i.Short.Value, 0 }));
        }

        /// <summary>
        /// Checks that everything that has an offset moves when branches before it get the short form: the targets of
        /// branches and of a switch, exception blocks, tokens, sequence points and scopes.
        /// </summary>
        [Fact]
        public void MovesWhatFollowsShortenedBranches()
        {
            using var u = TestUniverse.Create(Fixture.HostTargetFramework);
            u.Universe.SetSymbolWriterFactory(module => new PortablePdbSymbolWriter(module));

            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", true);
            var document = module.DefineDocument("Test.java", default, default, default);
            var type = module.DefineType("Type", TypeAttributes.Public);
            var method = type.DefineMethod("Exec", MethodAttributes.Public | MethodAttributes.Static, u.Import(typeof(int)), [u.Import(typeof(int))]);
            var called = type.DefineMethod("ThrowIfThree", MethodAttributes.Public | MethodAttributes.Static, null, [u.Import(typeof(int))]);
            var il = method.GetILGenerator();

            // each line begins with the load of its number, so that it can be found again
            void Line(int line)
            {
                il.MarkSequencePoint(document, line, 1, line, 10);
                il.Emit(OpCodes.Ldc_I4_S, (sbyte)line);
                il.Emit(OpCodes.Pop);
            }

            // while (x > 4) x--;
            var condition = il.DefineLabel();
            var body = il.DefineLabel();
            var end = il.DefineLabel();
            Line(1);
            il.Emit(OpCodes.Br, condition);
            il.MarkLabel(body);
            Line(2);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4_1);
            il.Emit(OpCodes.Sub);
            il.Emit(OpCodes.Starg_S, (byte)0);
            il.MarkLabel(condition);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4_4);
            il.Emit(OpCodes.Bgt, body);

            // int result = 0; switch (x) { case 0: result = 10; break; case 1: result = 20; break; }
            var result = il.DeclareLocal(u.Import(typeof(int)));
            var zero = il.DefineLabel();
            var one = il.DefineLabel();
            Line(3);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Switch, [zero, one]);
            il.Emit(OpCodes.Br, end);
            il.MarkLabel(zero);
            Line(4);
            il.Emit(OpCodes.Ldc_I4_S, (sbyte)10);
            il.Emit(OpCodes.Stloc, result);
            il.Emit(OpCodes.Br, end);
            il.MarkLabel(one);
            Line(5);
            il.Emit(OpCodes.Ldc_I4_S, (sbyte)20);
            il.Emit(OpCodes.Stloc, result);
            il.MarkLabel(end);

            // try { ThrowIfThree(x); } catch (Exception) { result += 100; } finally { result++; }
            il.BeginExceptionBlock();
            il.BeginExceptionBlock();
            Line(6);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Call, called);
            il.BeginCatchBlock(u.Import(typeof(System.Exception)));
            il.Emit(OpCodes.Pop);
            Line(7);
            il.Emit(OpCodes.Ldloc, result);
            il.Emit(OpCodes.Ldc_I4_S, (sbyte)100);
            il.Emit(OpCodes.Add);
            il.Emit(OpCodes.Stloc, result);
            il.EndExceptionBlock();
            il.BeginFinallyBlock();
            il.BeginScope();
            result.SetLocalSymInfo("result");
            Line(8);
            il.Emit(OpCodes.Ldloc, result);
            il.Emit(OpCodes.Ldc_I4_1);
            il.Emit(OpCodes.Add);
            il.Emit(OpCodes.Stloc, result);
            il.EndScope();
            Line(9);
            il.EndExceptionBlock();
            Line(10);
            il.Emit(OpCodes.Ldloc, result);
            il.Emit(OpCodes.Ret);
            il.ShortenBranches();

            // if (x == 3) throw new Exception();
            il = called.GetILGenerator();
            var other = il.DefineLabel();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ldc_I4_3);
            il.Emit(OpCodes.Bne_Un, other);
            il.Emit(OpCodes.Newobj, u.Import(typeof(System.Exception)).GetConstructor(Type.EmptyTypes)!);
            il.Emit(OpCodes.Throw);
            il.MarkLabel(other);
            il.Emit(OpCodes.Ret);
            il.ShortenBranches();

            type.CreateType();
            assembly.Save("Test.dll");
            u.Verify("Test.dll");

            var file = File.ReadAllBytes(Path.Combine(u.TempPath, "Test.dll"));
            var exec = System.Reflection.Assembly.Load(file).GetType("Type", true)!.GetMethod("Exec")!;
            Enumerable.Range(0, 7).Select(i => (int)exec.Invoke(null, [i])!).Should().Equal(11, 21, 1, 101, 1, 1, 1);

            using var pe = new PEReader(new MemoryStream(file));
            var bytes = GetMethodBody(pe, "Exec").GetILBytes()!;
            using var pdbProvider = MetadataReaderProvider.FromPortablePdbStream(File.OpenRead(Path.Combine(u.TempPath, "Test.pdb")));
            var pdb = pdbProvider.GetMetadataReader();

            // the line that begins at an offset
            int LineAt(int offset)
            {
                bytes[offset].Should().Be((byte)OpCodes.Ldc_I4_S.Value);
                return bytes[offset + 1];
            }

            var points = pdb.MethodDebugInformation.SelectMany(i => pdb.GetMethodDebugInformation(i).GetSequencePoints()).ToList();
            points.Select(i => i.StartLine).Should().Equal(Enumerable.Range(1, 10));
            points.Select(i => LineAt(i.Offset)).Should().Equal(Enumerable.Range(1, 10));

            var scope = pdb.LocalScopes.Select(pdb.GetLocalScope).Single(i => i.GetLocalVariables().Count > 0);
            LineAt(scope.StartOffset).Should().Be(8);
            LineAt(scope.EndOffset).Should().Be(9);
        }

        /// <summary>
        /// Gets the body of a method.
        /// </summary>
        /// <param name="pe">The assembly.</param>
        /// <param name="name">The name of the method.</param>
        /// <returns>The body.</returns>
        static MethodBodyBlock GetMethodBody(PEReader pe, string name)
        {
            var md = pe.GetMetadataReader();
            return pe.GetMethodBody(md.MethodDefinitions.Select(md.GetMethodDefinition).Single(i => md.GetString(i.Name) == name).RelativeVirtualAddress);
        }

        /// <summary>
        /// Saves an assembly with a method that pushes a <see langword="null"/> argument and a zero function pointer and
        /// then emits the given <c>calli</c>.
        /// </summary>
        /// <param name="u">The universe to define the assembly in.</param>
        /// <param name="calli">Emits the <c>calli</c> instruction.</param>
        /// <returns>The path of the saved assembly.</returns>
        static string EmitCalli(TestUniverse u, System.Action<ILGenerator> calli)
        {
            var assembly = u.DefineAssembly();
            var module = assembly.DefineDynamicModule("Test", "Test.dll", false);
            var type = module.DefineType("Type");
            var method = type.DefineMethod("Exec", MethodAttributes.Public | MethodAttributes.Static, null, Type.EmptyTypes);
            var il = method.GetILGenerator();
            il.Emit(OpCodes.Ldnull);
            il.Emit(OpCodes.Ldc_I4_0);
            il.Emit(OpCodes.Conv_I);
            calli(il);
            il.Emit(OpCodes.Pop);
            il.Emit(OpCodes.Ret);
            type.CreateType();
            assembly.Save("Test.dll");
            return Path.Combine(u.TempPath, "Test.dll");
        }

        /// <summary>
        /// Reads the stand-alone method signatures of an assembly with System.Reflection.Metadata.
        /// </summary>
        /// <param name="file">The path of the assembly.</param>
        /// <returns>The method signatures, formatted by <see cref="SignatureNameProvider.Format"/>.</returns>
        static string[] ReadStandAloneSignatures(string file)
        {
            using var pe = new PEReader(File.OpenRead(file));
            var md = pe.GetMetadataReader();
            var provider = new SignatureNameProvider();
            return Enumerable.Range(1, System.Reflection.Metadata.Ecma335.MetadataReaderExtensions.GetTableRowCount(md, System.Reflection.Metadata.Ecma335.TableIndex.StandAloneSig))
                .Select(i => md.GetStandaloneSignature(System.Reflection.Metadata.Ecma335.MetadataTokens.StandaloneSignatureHandle(i)))
                .Where(i => i.GetKind() == StandaloneSignatureKind.Method)
                .Select(i => SignatureNameProvider.Format(i.DecodeMethodSignature(provider, null)))
                .ToArray();
        }

    }

}
