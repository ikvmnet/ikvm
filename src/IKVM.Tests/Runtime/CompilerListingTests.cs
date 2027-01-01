using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Linking;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

using ClassFile = ClassFile<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;
using Compiler = Compiler<FakeCompilerSystem, FakeCompilingClass, TestJvmTypeSystem, TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod, FakeCodeEmitter, FakeClrType, FakeClrField, FakeClrMethod>;

/// <summary>
/// Compiles methods against <see cref="FakeCompilerSystem"/>, and compares the listings that <see cref="IlasmSink"/>
/// writes with snapshots.
/// </summary>
/// <remarks>
/// The type system needs neither a booted runtime nor a reflection library, but the module initializer of IKVM.Runtime
/// still boots the runtime in this test project.
/// </remarks>
[TestClass]
public class CompilerListingTests
{

    /// <summary>
    /// Compiles the static method with the given name of the class that <paramref name="builder"/> builds, which has to be
    /// valid.
    /// </summary>
    static string Compile(TestClassBuilder builder, string name, bool emitSymbols = false)
    {
        var listing = Compile(builder, name, emitSymbols, out var result);
        result.Error.Should().BeNull();
        return listing;
    }

    /// <summary>
    /// Compiles the static method with the given name of the class that <paramref name="builder"/> builds, which need
    /// not be valid.
    /// </summary>
    /// <param name="result">What the compiler reports about the method, such as why it is invalid.</param>
    /// <returns>The listing of the compiled method.</returns>
    static string Compile(TestClassBuilder builder, string name, bool emitSymbols, out CompileResult result)
    {
        var context = new FakeContext();
        using var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(builder.ToArray());
        var classFile = new ClassFile(context.Jvm, decoder, builder.Name, ClassFileParseOptions.LineNumberTable | ClassFileParseOptions.LocalVariableTable, []);
        var m = classFile.Methods.Single(i => i.Name == name);
        var type = new TestJavaType(builder.Name, TestTypes.Object);
        classFile.Link(type, LoadMode.Link);
        var method = new TestJavaMethod(type, m.AccessFlags, name, m.Signature, context.Jvm.GetArgTypeListFromSignature(type, m.Signature, LoadMode.Link), context.Jvm.GetReturnTypeFromSignature(type, m.Signature, LoadMode.Link));
        context.ClrTypes.Add(type, FakeClrType.Class(builder.Name));

        var system = new FakeCompilerSystem(context);
        var il = new FakeCodeEmitter();
        Compiler.Compile(system, new FakeCompilingClass(), null, type, method, classFile, m, il, emitSymbols, true, out result);
        return IlasmSink.Write(FakeClrMethod.Static(system.GetClrType(method.ReturnType), system.GetClrType(type), name, method.Parameters.Select(i => system.GetClrType(i)).ToArray()), il);
    }

    /// <summary>
    /// Compiles a static method of the source in <see cref="CompilerTests"/>, assembled as javac 8 writes it. Its listing
    /// also has to have the opcodes that the runtime compiles the same method to.
    /// </summary>
    static void MatchSnapshots(string name, string descriptor, ushort maxStack, ushort maxLocals, Action<TestClassBuilder, CodeBuilder> emit)
    {
        var builder = new TestClassBuilder("CompilerSnapshotTest");
        builder.AddMethod(AccessFlag.Static, name, descriptor, maxStack, maxLocals, (code, handlers) => emit(builder, code));

        var listing = Compile(builder, name);
        SnapshotAssert.MatchListing("CompilerSnapshotTest." + name, listing);
        SnapshotAssert.MatchRuntimeOpCodes("CompilerSnapshotTest." + name, listing);
    }

    /// <summary>
    /// The arithmetic instructions for 'int'. A divisor of -1 is treated separately, because the CLR throws an
    /// exception where Java overflows silently.
    /// </summary>
    [TestMethod]
    public void Arithmetic()
    {
        // static int arithmetic(int a, int b) { return ((a + b) * (a - b) / b % 7) << 2 >> 1 >>> 1 ^ a | b & ~a; }
        MatchSnapshots("arithmetic", "(II)I", 4, 2, (c, code) => code
            .Iload0().Iload1().Iadd()
            .Iload0().Iload1().Isub()
            .Imul()
            .Iload1().Idiv()
            .Bipush(7).Irem()
            .Iconst2().Ishl()
            .Iconst1().Ishr()
            .Iconst1().Iushr()
            .Iload0().Ixor()
            .Iload1().Iload0().IconstM1().Ixor().Iand()
            .Ior()
            .Ireturn());
    }

    /// <summary>
    /// The arithmetic instructions for 'long'. The distance of a shift is masked as in Java, because the CLR does not
    /// do that.
    /// </summary>
    [TestMethod]
    public void Longs()
    {
        // static long longs(long a, long b, int s) { return (a * b + a / b - a % b) << s >> s >>> s ^ (a | b & ~a); }
        MatchSnapshots("longs", "(JJI)J", 10, 5, (c, code) => code
            .Lload0().Lload2().Lmul()
            .Lload0().Lload2().Ldiv()
            .Ladd()
            .Lload0().Lload2().Lrem()
            .Lsub()
            .Iload(4).Lshl()
            .Iload(4).Lshr()
            .Iload(4).Lushr()
            .Lload0().Lload2().Lload0().Ldc2W(c.Constants.GetOrAddLong(-1)).Lxor().Land().Lor()
            .Lxor()
            .Lreturn());
    }

    /// <summary>
    /// The arithmetic instructions for 'double'.
    /// </summary>
    [TestMethod]
    public void Doubles()
    {
        // static double doubles(double a, double b) { return a * b / 3.0 + a % b - -a; }
        MatchSnapshots("doubles", "(DD)D", 6, 4, (c, code) => code
            .Dload0().Dload2().Dmul()
            .Ldc2W(c.Constants.GetOrAddDouble(3.0)).Ddiv()
            .Dload0().Dload2().Drem()
            .Dadd()
            .Dload0().Dneg()
            .Dsub()
            .Dreturn());
    }

    /// <summary>
    /// The arithmetic instructions for 'float'. Results are converted to 'float', because the CLR may calculate them
    /// with a higher precision.
    /// </summary>
    [TestMethod]
    public void Floats()
    {
        // static float floats(float a, float b) { return a * b / 3.0f + a % b - -a; }
        MatchSnapshots("floats", "(FF)F", 3, 2, (c, code) => code
            .Fload0().Fload1().Fmul()
            .Ldc(c.Constants.GetOrAddFloat(3.0f)).Fdiv()
            .Fload0().Fload1().Frem()
            .Fadd()
            .Fload0().Fneg()
            .Fsub()
            .Freturn());
    }

    /// <summary>
    /// The conversions between numeric types. Those from a floating-point type to an integral one call the runtime,
    /// because the CLR does not define the result for every value as Java does.
    /// </summary>
    [TestMethod]
    public void Conversions()
    {
        // static int conversions(double d, long l, float f, int i) { return (int) d + (int) l + (int) f + (byte) i + (char) i + (short) i + (int) (long) d + (int) (float) l + (int) (double) f; }
        MatchSnapshots("conversions", "(DJFI)I", 3, 6, (c, code) => code
            .Dload0().D2i()
            .Lload2().L2i().Iadd()
            .Fload(4).F2i().Iadd()
            .Iload(5).I2b().Iadd()
            .Iload(5).I2c().Iadd()
            .Iload(5).I2s().Iadd()
            .Dload0().D2l().L2i().Iadd()
            .Lload2().L2f().F2i().Iadd()
            .Fload(4).F2d().D2i().Iadd()
            .Ireturn());
    }

    /// <summary>
    /// Comparisons of 'long', 'double' and 'float' values in 'if' statements. The instruction that compares and the
    /// branch after it become one branch, which treats a NaN as Java does.
    /// </summary>
    [TestMethod]
    public void Compares()
    {
        // static int compares(long a, long b, double c, double d, float e, float f) { int r = 0; if (a < b) r++; if (c > d) r += 2; if (c <= d) r += 4; if (e < f) r += 8; if (e >= f) r += 16; return r; }
        MatchSnapshots("compares", "(JJDDFF)I", 4, 11, (c, code) =>
        {
            // the end of each if statement
            var end1 = code.DefineLabel();
            var end2 = code.DefineLabel();
            var end3 = code.DefineLabel();
            var end4 = code.DefineLabel();
            var end5 = code.DefineLabel();

            code.Iconst0().Istore(10);
            code.Lload0().Lload2().Lcmp().Ifge(end1).Iinc(10, 1).MarkLabel(end1);
            code.Dload(4).Dload(6).Dcmpl().Ifle(end2).Iinc(10, 2).MarkLabel(end2);
            code.Dload(4).Dload(6).Dcmpg().Ifgt(end3).Iinc(10, 4).MarkLabel(end3);
            code.Fload(8).Fload(9).Fcmpg().Ifge(end4).Iinc(10, 8).MarkLabel(end4);
            code.Fload(8).Fload(9).Fcmpl().Iflt(end5).Iinc(10, 16).MarkLabel(end5);
            code.Iload(10).Ireturn();
        });
    }

    /// <summary>
    /// A 'for' loop, with its test at the start and a branch back to it at the end.
    /// </summary>
    [TestMethod]
    public void Loop()
    {
        // static int loop(int n) { int s = 0; for (int i = 0; i < n; i++) s += i; return s; }
        MatchSnapshots("loop", "(I)I", 2, 3, (c, code) =>
        {
            var test = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iconst0().Istore1().Iconst0().Istore2();
            code.MarkLabel(test).Iload2().Iload0().IfIcmpge(end);
            code.Iload1().Iload2().Iadd().Istore1().Iinc(2, 1).Goto(test);
            code.MarkLabel(end).Iload1().Ireturn();
        });
    }

    /// <summary>
    /// An endless loop that a 'break' leaves.
    /// </summary>
    [TestMethod]
    public void WhileTrueBreak()
    {
        // static int whileTrueBreak(int n) { int i = 0; while (true) { if (i > n) break; i += 2; } return i; }
        MatchSnapshots("whileTrueBreak", "(I)I", 2, 2, (c, code) =>
        {
            var test = code.DefineLabel();
            var body = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iconst0().Istore1();
            code.MarkLabel(test).Iload1().Iload0().IfIcmple(body).Goto(end);
            code.MarkLabel(body).Iinc(1, 2).Goto(test);
            code.MarkLabel(end).Iload1().Ireturn();
        });
    }

    /// <summary>
    /// A 'tableswitch', which javac writes for cases that follow one another. It becomes a 'switch' in IL.
    /// </summary>
    [TestMethod]
    public void TableSwitch()
    {
        // static int tableSwitch(int x) { switch (x) { case 0: return 10; case 1: return 11; case 2: return 12; default: return -1; } }
        MatchSnapshots("tableSwitch", "(I)I", 1, 1, (c, code) =>
        {
            var case0 = code.DefineLabel();
            var case1 = code.DefineLabel();
            var case2 = code.DefineLabel();
            var other = code.DefineLabel();

            code.Iload0().TableSwitch(other, 0, [case0, case1, case2]);
            code.MarkLabel(case0).Bipush(10).Ireturn();
            code.MarkLabel(case1).Bipush(11).Ireturn();
            code.MarkLabel(case2).Bipush(12).Ireturn();
            code.MarkLabel(other).IconstM1().Ireturn();
        });
    }

    /// <summary>
    /// A 'lookupswitch', which javac writes for cases that are far apart. It becomes a comparison for each case.
    /// </summary>
    [TestMethod]
    public void LookupSwitch()
    {
        // static int lookupSwitch(int x) { switch (x) { case 1: return 1; case 1000: return 2; case -5: return 3; default: return 0; } }
        MatchSnapshots("lookupSwitch", "(I)I", 1, 1, (c, code) =>
        {
            var case1 = code.DefineLabel();
            var case1000 = code.DefineLabel();
            var caseMinus5 = code.DefineLabel();
            var other = code.DefineLabel();

            code.Iload0().LookupSwitch(other, [(-5, caseMinus5), (1, case1), (1000, case1000)]);
            code.MarkLabel(case1).Iconst1().Ireturn();
            code.MarkLabel(case1000).Iconst2().Ireturn();
            code.MarkLabel(caseMinus5).Iconst3().Ireturn();
            code.MarkLabel(other).Iconst0().Ireturn();
        });
    }

    /// <summary>
    /// Variables of the types 'long' and 'double', which take two slots each in the JVM and one local each in IL.
    /// </summary>
    [TestMethod]
    public void WideLocals()
    {
        // static long wideLocals(long a, double b) { long c = a; double d = b; c += 1; d *= 2; return c + (long) d; }
        MatchSnapshots("wideLocals", "(JD)J", 4, 8, (c, code) => code
            .Lload0().Lstore(4)
            .Dload2().Dstore(6)
            .Lload(4).Lconst1().Ladd().Lstore(4)
            .Dload(6).Ldc2W(c.Constants.GetOrAddDouble(2.0)).Dmul().Dstore(6)
            .Lload(4).Dload(6).D2l().Ladd()
            .Lreturn());
    }

    /// <summary>
    /// With symbols, y, a dead store, has a local, and x and y have a scope each. The argument has none, because it has no
    /// local. x has one local for both of its values either way.
    /// </summary>
    [TestMethod]
    public void LocalsWithAndWithoutSymbols()
    {
        // static int m(int a) { int x = a; int y = x; x = 7; return x; }, as javac -g writes it
        static TestClassBuilder Build()
        {
            var builder = new TestClassBuilder("CompilerSymbols");
            var c = builder.Constants;
            builder.AddMethod(AccessFlag.Static, "m", "(I)I", 1, 3, (code, handlers) => code.Iload0().Istore1().Iload1().Istore2().Bipush(7).Istore1().Iload1().Ireturn(), attributes => attributes
                .LocalVariableTable(e => e
                    .LocalVariable(0, 9, c.GetOrAddUtf8("a"), c.GetOrAddUtf8("I"), 0)
                    .LocalVariable(2, 7, c.GetOrAddUtf8("x"), c.GetOrAddUtf8("I"), 1)
                    .LocalVariable(4, 5, c.GetOrAddUtf8("y"), c.GetOrAddUtf8("I"), 2)));
            return builder;
        }

        SnapshotAssert.MatchListing("CompilerSymbols.m", Compile(Build(), "m", emitSymbols: true));
        SnapshotAssert.MatchListing("CompilerSymbols.m.nosymbols", Compile(Build(), "m"));
    }

    /// <summary>
    /// An argument has no scope, also if another variable takes its slot, because only a local needs a name.
    /// </summary>
    [TestMethod]
    public void ScopeOfVariableInSlotOfArgument()
    {
        // iload_0 pop iconst_2 istore_0 iload_0 ireturn, at offsets 0 to 5; the store starts the variable b, in the slot
        // that the argument a had
        var builder = new TestClassBuilder("CompilerScopes");
        var c = builder.Constants;
        builder.AddMethod(AccessFlag.Static, "m", "(I)I", 1, 1, (code, handlers) => code.Iload0().Pop().Iconst2().Istore0().Iload0().Ireturn(), attributes => attributes
            .LocalVariableTable(e => e
                .LocalVariable(0, 3, c.GetOrAddUtf8("a"), c.GetOrAddUtf8("I"), 0)
                .LocalVariable(4, 2, c.GetOrAddUtf8("b"), c.GetOrAddUtf8("I"), 0)));

        SnapshotAssert.MatchListing("CompilerScopes.m", Compile(builder, "m", emitSymbols: true));
    }

    /// <summary>
    /// A boolean argument is copied to a local of the type that it has on the stack, which has its name in the whole method.
    /// </summary>
    [TestMethod]
    public void ArgumentThatIsCopiedToLocal()
    {
        // static int m(boolean b) { return b ? 1 : 2; }, as javac -g writes it
        var builder = new TestClassBuilder("CompilerArgument");
        var c = builder.Constants;
        builder.AddMethod(AccessFlag.Static, "m", "(Z)I", 1, 1, (code, handlers) =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifeq(other).Iconst1().Goto(end);
            code.MarkLabel(other).Iconst2();
            code.MarkLabel(end).Ireturn();
        }, attributes => attributes.LocalVariableTable(e => e.LocalVariable(0, 10, c.GetOrAddUtf8("b"), c.GetOrAddUtf8("Z"), 0)));

        SnapshotAssert.MatchListing("CompilerArgument.m", Compile(builder, "m", emitSymbols: true));
    }

    /// <summary>
    /// A variable that is assigned on two paths has an entry for each of them, and a scope for each entry names its local.
    /// </summary>
    [TestMethod]
    public void ScopesOfVariableWithTwoEntries()
    {
        // static int m(int a) { int x; if (a > 0) x = 1; else x = 2; return x; }, as javac -g writes it
        var builder = new TestClassBuilder("CompilerTwoEntries");
        var c = builder.Constants;
        builder.AddMethod(AccessFlag.Static, "m", "(I)I", 1, 2, (code, handlers) =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifle(other).Iconst1().Istore1().Goto(end);
            code.MarkLabel(other).Iconst2().Istore1();
            code.MarkLabel(end).Iload1().Ireturn();
        }, attributes => attributes
            .LocalVariableTable(e => e
                .LocalVariable(6, 3, c.GetOrAddUtf8("x"), c.GetOrAddUtf8("I"), 1)
                .LocalVariable(0, 13, c.GetOrAddUtf8("a"), c.GetOrAddUtf8("I"), 0)
                .LocalVariable(11, 2, c.GetOrAddUtf8("x"), c.GetOrAddUtf8("I"), 1)));

        SnapshotAssert.MatchListing("CompilerTwoEntries.m", Compile(builder, "m", emitSymbols: true));
    }

    /// <summary>
    /// The scope of x begins in that of y and ends after it. As scopes have to be nested, x has a second one where y ends.
    /// </summary>
    [TestMethod]
    public void ScopesOfOverlappingVariables()
    {
        // static int m(int a) { int x; if (a > 0) { x = 1; } else { int y = a; x = y; y++; } return x; }, as javac -g writes it
        var builder = new TestClassBuilder("CompilerOverlap");
        var c = builder.Constants;
        builder.AddMethod(AccessFlag.Static, "m", "(I)I", 1, 3, (code, handlers) =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifle(other).Iconst1().Istore1().Goto(end);
            code.MarkLabel(other).Iload0().Istore2().Iload2().Istore1().Iinc(2, 1);
            code.MarkLabel(end).Iload1().Ireturn();
        }, attributes => attributes
            .LocalVariableTable(e => e
                .LocalVariable(6, 3, c.GetOrAddUtf8("x"), c.GetOrAddUtf8("I"), 1)
                .LocalVariable(11, 5, c.GetOrAddUtf8("y"), c.GetOrAddUtf8("I"), 2)
                .LocalVariable(0, 18, c.GetOrAddUtf8("a"), c.GetOrAddUtf8("I"), 0)
                .LocalVariable(13, 5, c.GetOrAddUtf8("x"), c.GetOrAddUtf8("I"), 1)));

        SnapshotAssert.MatchListing("CompilerOverlap.m", Compile(builder, "m", emitSymbols: true));
    }

    /// <summary>
    /// The second entry of x has a scope for each of its two locals: the one for 1 and 2, which are loaded together, and that
    /// for 3.
    /// </summary>
    [TestMethod]
    public void ScopesOfVariableInTwoLocals()
    {
        // static int m(int a) { int x; if (a > 0) { x = 1; a = x; } else { x = 2; } a += x; x = 3; return a + x; }, as javac -g writes it
        var builder = new TestClassBuilder("CompilerTwoLocals");
        var c = builder.Constants;
        builder.AddMethod(AccessFlag.Static, "m", "(I)I", 2, 2, (code, handlers) =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifle(other).Iconst1().Istore1().Iload1().Istore0().Goto(end);
            code.MarkLabel(other).Iconst2().Istore1();
            code.MarkLabel(end).Iload0().Iload1().Iadd().Istore0();
            code.Iconst3().Istore1().Iload0().Iload1().Iadd().Ireturn();
        }, attributes => attributes
            .LocalVariableTable(e => e
                .LocalVariable(6, 5, c.GetOrAddUtf8("x"), c.GetOrAddUtf8("I"), 1)
                .LocalVariable(0, 23, c.GetOrAddUtf8("a"), c.GetOrAddUtf8("I"), 0)
                .LocalVariable(13, 10, c.GetOrAddUtf8("x"), c.GetOrAddUtf8("I"), 1)));

        SnapshotAssert.MatchListing("CompilerTwoLocals.m", Compile(builder, "m", emitSymbols: true));
    }

    /// <summary>
    /// A scope for the whole method has only one name for a local, so a second variable in the slot of a copied argument gets
    /// a scope of its own.
    /// </summary>
    [TestMethod]
    public void ScopeOfSecondVariableInSlotOfCopiedArgument()
    {
        // static int m(boolean b) { return b; }, if that were allowed, with an entry for c that is like the one for b
        var builder = new TestClassBuilder("CompilerTwoNames");
        var c = builder.Constants;
        builder.AddMethod(AccessFlag.Static, "m", "(Z)I", 1, 1, (code, handlers) => code.Iload0().Ireturn(), attributes => attributes
            .LocalVariableTable(e => e
                .LocalVariable(0, 2, c.GetOrAddUtf8("b"), c.GetOrAddUtf8("Z"), 0)
                .LocalVariable(0, 2, c.GetOrAddUtf8("c"), c.GetOrAddUtf8("Z"), 0)));

        SnapshotAssert.MatchListing("CompilerTwoNames.m", Compile(builder, "m", emitSymbols: true));
    }

    /// <summary>
    /// The code of a static synchronized method is in an exception block, and the scope of x ends in it, before the finally
    /// block begins.
    /// </summary>
    [TestMethod]
    public void ScopeInStaticSynchronizedMethod()
    {
        // static synchronized int m(int a) { int x = a + 1; return x; }, as javac -g writes it
        var builder = new TestClassBuilder("CompilerSynchronized");
        var c = builder.Constants;
        builder.AddMethod(AccessFlag.Static | AccessFlag.Synchronized, "m", "(I)I", 2, 2, (code, handlers) => code.Iload0().Iconst1().Iadd().Istore1().Iload1().Ireturn(), attributes => attributes
            .LocalVariableTable(e => e
                .LocalVariable(0, 6, c.GetOrAddUtf8("a"), c.GetOrAddUtf8("I"), 0)
                .LocalVariable(4, 2, c.GetOrAddUtf8("x"), c.GetOrAddUtf8("I"), 1)));

        SnapshotAssert.MatchListing("CompilerSynchronized.m", Compile(builder, "m", emitSymbols: true));
    }

    /// <summary>
    /// The scope of q ends before the code that leaves the try block, and that of n, which is in scope up to the last
    /// instruction of the handler, before the end of the fault block.
    /// </summary>
    [TestMethod]
    public void ScopesInTryAndFaultBlock()
    {
        // static int m(int a, int b) { try { int q = a + b; a = q; } finally { int n = a; b = n; } return b; }, as javac -g
        // writes it, except that the second n ends with the handler, as kotlinc has it, and not before the exception is thrown
        var builder = new TestClassBuilder("CompilerFault");
        var c = builder.Constants;
        builder.AddMethod(AccessFlag.Static, "m", "(II)I", 2, 5, (code, handlers) =>
        {
            var end = code.DefineLabel();

            code.Iload0().Iload1().Iadd().Istore2().Iload2().Istore0();
            code.Iload0().Istore2().Iload2().Istore1().Goto(end);
            code.Astore3().Iload0().Istore(4).Iload(4).Istore1().Aload3().Athrow();
            code.MarkLabel(end).Iload1().Ireturn();
            handlers.Add((0, 6, 13, default));
        }, attributes => attributes
            .LocalVariableTable(e => e
                .LocalVariable(4, 2, c.GetOrAddUtf8("q"), c.GetOrAddUtf8("I"), 2)
                .LocalVariable(8, 2, c.GetOrAddUtf8("n"), c.GetOrAddUtf8("I"), 2)
                .LocalVariable(17, 5, c.GetOrAddUtf8("n"), c.GetOrAddUtf8("I"), 4)
                .LocalVariable(0, 24, c.GetOrAddUtf8("a"), c.GetOrAddUtf8("I"), 0)
                .LocalVariable(0, 24, c.GetOrAddUtf8("b"), c.GetOrAddUtf8("I"), 1)));

        SnapshotAssert.MatchListing("CompilerFault.m", Compile(builder, "m", emitSymbols: true));
    }

    /// <summary>
    /// An instruction has the line of the first entry for its offset that has one, whatever the order of the table.
    /// </summary>
    [TestMethod]
    public void LineNumbers()
    {
        // iload_0 iload_1 idiv iload_1 irem ireturn, at offsets 0 to 5
        var builder = new TestClassBuilder("CompilerLines");
        builder.AddMethod(AccessFlag.Static, "m", "(II)I", 2, 2, (code, handlers) => code.Iload0().Iload1().Idiv().Iload1().Irem().Ireturn(), attributes => attributes
            .LineNumberTable(e => e.LineNumber(3, 12).LineNumber(0, 0).LineNumber(0, 10).LineNumber(0, 11).LineNumber(5, 13)));

        var rows = Compile(builder, "m").Split('\n').Select(i => i.Trim()).ToArray();
        rows.Zip(rows.Skip(1), (row, next) => row + ": " + next).Where(i => i.StartsWith(".line")).Should().Equal(".line 10: ldarg.0", ".line 12: ldarg.1", ".line 13: ret");
    }

    /// <summary>
    /// The compiler reports why a method is invalid, and writes code that throws the error.
    /// </summary>
    [TestMethod]
    public void MethodThatDoesNotVerify()
    {
        var builder = new TestClassBuilder("CompilerVerify");
        builder.AddMethod(AccessFlag.Static, "m", "()I", 1, 0, (code, handlers) => code.Iconst1().Iadd().Ireturn());

        var listing = Compile(builder, "m", false, out var result);
        SnapshotAssert.MatchListing("CompilerVerify.m", listing);
        listing.Should().Contain(result.Error.Should().BeOfType<VerifyException>().Which.Message);
    }

}
