using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// A branch gets its short form if its target is near enough: up to 127 bytes behind the branch, or 128 bytes in front of its end. If a target is farther away than that, the
/// method can't be created with the short form.
/// </summary>
[TestClass]
public class ShortBranchTests
{

    const string ClassName = "ShortBranchTest";

    const string Source = """
        public class ShortBranchTest {

            static String compareInts(int a, int b) {
                String s = "";
                if (a == b) s += "== ";
                if (a != b) s += "!= ";
                if (a < b) s += "< ";
                if (a <= b) s += "<= ";
                if (a > b) s += "> ";
                if (a >= b) s += ">= ";
                return s.trim();
            }

            static String compareLongs(long a, long b) {
                String s = "";
                if (a == b) s += "== ";
                if (a != b) s += "!= ";
                if (a < b) s += "< ";
                if (a <= b) s += "<= ";
                if (a > b) s += "> ";
                if (a >= b) s += ">= ";
                return s.trim();
            }

            static String compareFloats(float a, float b) {
                String s = "";
                if (a == b) s += "== ";
                if (a != b) s += "!= ";
                if (a < b) s += "< ";
                if (a <= b) s += "<= ";
                if (a > b) s += "> ";
                if (a >= b) s += ">= ";
                return s.trim();
            }

            static String compareDoubles(double a, double b) {
                String s = "";
                if (a == b) s += "== ";
                if (a != b) s += "!= ";
                if (a < b) s += "< ";
                if (a <= b) s += "<= ";
                if (a > b) s += "> ";
                if (a >= b) s += ">= ";
                return s.trim();
            }

            static String compareWithNull(Object a) {
                String s = "";
                if (a == null) s += "== ";
                if (a != null) s += "!= ";
                return s.trim();
            }

            static int countWithLoop(int a) {
                int count = 0;
                while (a-- > 0) count++;
                return count;
            }

            static int leaveTryBlock(int a) {
                int result = 0;
                try {
                    if (a > 0) result = 1;
                } finally {
                    result += 10;
                }
                return result;
            }

        }
        """;

    /// <summary>
    /// Instructions that a branch leads over, by name. They are never executed.
    /// </summary>
    static readonly Dictionary<string, Action<CodeEmitter>> SkippedInstructions = new()
    {
        ["nothing"] = il => { },
        ["ldc.i8"] = il =>
        {
            il.EmitLdc_I8(1);
            il.Emit(OpCodes.Pop);
        },
        ["ldc.r4"] = il =>
        {
            il.EmitLdc_R4(1);
            il.Emit(OpCodes.Pop);
        },
        ["ldc.r8"] = il =>
        {
            il.EmitLdc_R8(1);
            il.Emit(OpCodes.Pop);
        },
        ["ldstr"] = il =>
        {
            il.Emit(OpCodes.Ldstr, "text");
            il.Emit(OpCodes.Pop);
        },
        ["unaligned"] = il =>
        {
            il.EmitLdarga(0);
            il.EmitUnaligned(1);
            il.Emit(OpCodes.Ldind_I4);
            il.Emit(OpCodes.Pop);
        },
        ["call"] = il =>
        {
            il.Emit(OpCodes.Call, typeof(GC).GetMethod(nameof(GC.Collect), Type.EmptyTypes));
        },
        ["switch"] = il =>
        {
            var label = il.DefineLabel();
            il.EmitLdarg(0);
            il.EmitSwitch([label, label, label]);
            il.MarkLabel(label);
        },
        ["short branch"] = il =>
        {
            var label = il.DefineLabel();
            il.EmitBr(label);
            il.MarkLabel(label);
        },
        ["fifth local"] = il =>
        {
            var locals = Enumerable.Range(0, 5).Select(i => il.DeclareLocal(typeof(int))).ToArray();
            il.Emit(OpCodes.Ldloc, locals[4]);
            il.Emit(OpCodes.Pop);
        },
        ["memory barrier"] = il =>
        {
            il.EmitMemoryBarrier();
        },
        ["monitor"] = il =>
        {
            il.Emit(OpCodes.Ldnull);
            il.EmitMonitorEnter();
            il.Emit(OpCodes.Ldnull);
            il.EmitMonitorExit();
        },
        ["tail call prevention"] = il =>
        {
            il.EmitTailCallPrevention();
        },
        ["clear stack"] = il =>
        {
            il.EmitClearStack();
        },
        ["try catch"] = il =>
        {
            il.BeginExceptionBlock();
            il.BeginCatchBlock(typeof(Exception));
            il.Emit(OpCodes.Pop);
            il.EndExceptionBlock();
        },
        ["try finally"] = il =>
        {
            il.BeginExceptionBlock();
            il.BeginFinallyBlock();
            il.EndExceptionBlock();
        },
        ["try catch finally"] = il =>
        {
            il.BeginExceptionBlock();
            il.BeginCatchBlock(typeof(Exception));
            il.Emit(OpCodes.Pop);
            il.BeginFinallyBlock();
            il.EndExceptionBlock();
        },
        ["try fault"] = il =>
        {
            il.BeginExceptionBlock();
            il.BeginFaultBlock();
            il.EndExceptionBlock();
        },
    };

    static Type type;

    /// <summary>
    /// Compiles the Java methods for the tests.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source)]);
        compiler.Compile();
        type = LoadedClass.Load(ClassName, compiler.GetClassBytes(ClassName)).GetRuntimeType();
    }

    /// <summary>
    /// Calls one of the Java methods.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="arguments"></param>
    /// <returns></returns>
    static object Invoke(string name, params object[] arguments)
    {
        return type.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, arguments);
    }

    /// <summary>
    /// Creates a method that takes an int and returns an int.
    /// </summary>
    /// <param name="emit">Emits the instructions of the method.</param>
    /// <returns></returns>
    static MethodInfo CreateMethod(Action<CodeEmitter> emit)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(nameof(ShortBranchTests)), AssemblyBuilderAccess.Run);
        var typeBuilder = assembly.DefineDynamicModule(nameof(ShortBranchTests)).DefineType("Created");
        var methodBuilder = typeBuilder.DefineMethod("method", MethodAttributes.Public | MethodAttributes.Static, typeof(int), [typeof(int)]);

        var il = JVM.Context.CodeEmitterFactory.Create(methodBuilder);
        emit(il);
        il.DoEmit();

        return typeBuilder.CreateType().GetMethod("method");
    }

    /// <summary>
    /// Emits <c>return 7;</c>, which takes 2 bytes.
    /// </summary>
    /// <param name="il"></param>
    static void EmitReturn(CodeEmitter il)
    {
        il.Emit(OpCodes.Ldc_I4_7);
        il.Emit(OpCodes.Ret);
    }

    /// <summary>
    /// Emits instructions of one byte that do nothing.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="count"></param>
    static void EmitNops(CodeEmitter il, int count)
    {
        for (int i = 0; i < count; i++)
            il.Emit(OpCodes.Nop);
    }

    /// <summary>
    /// Gets the name of the only <c>brtrue</c> or <c>brtrue.s</c> of a method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    static string GetBranch(MethodInfo method)
    {
        return ILFormatter.GetInstructionNames(method).Single(i => i.StartsWith("brtrue"));
    }

    /// <summary>
    /// A branch forward is short if up to 127 bytes stand between it and its target.
    /// </summary>
    /// <param name="skipped">The name of the instructions that the branch leads over.</param>
    /// <param name="tolerance">The number of bytes that the emitter counts too many, because it doesn't know exactly what the generator adds to an exception block.</param>
    [TestMethod]
    [DataRow("nothing", 0)]
    [DataRow("ldc.i8", 0)]
    [DataRow("ldc.r4", 0)]
    [DataRow("ldc.r8", 0)]
    [DataRow("ldstr", 0)]
    [DataRow("unaligned", 0)]
    [DataRow("call", 0)]
    [DataRow("switch", 0)]
    [DataRow("short branch", 0)]
    [DataRow("fifth local", 0)]
    [DataRow("memory barrier", 0)]
    [DataRow("monitor", 0)]
    [DataRow("tail call prevention", 0)]
    [DataRow("clear stack", 0)]
    [DataRow("try catch", 0)]
    [DataRow("try finally", 9)]
    [DataRow("try catch finally", 4)]
    [DataRow("try fault", 4)]
    public void BranchForwardReaches127Bytes(string skipped, int tolerance)
    {
        var size = CreateMethod(il => { SkippedInstructions[skipped](il); EmitReturn(il); }).GetMethodBody().GetILAsByteArray().Length - 2;

        for (int distance = 125 - tolerance; distance < 130; distance++)
        {
            var method = CreateMethod(il =>
            {
                var target = il.DefineLabel();
                il.EmitLdarg(0);
                il.EmitBrtrue(target);
                SkippedInstructions[skipped](il);
                EmitNops(il, distance - size);
                il.MarkLabel(target);
                EmitReturn(il);
            });

            method.Invoke(null, [1]).Should().Be(7);

            if (distance <= 127 - tolerance)
                GetBranch(method).Should().Be("brtrue.s", "the target is {0} bytes away", distance);
            else if (distance > 127)
                GetBranch(method).Should().Be("brtrue", "the target is {0} bytes away", distance);
        }
    }

    /// <summary>
    /// A branch back is short if its target lies up to 128 bytes in front of the end of the branch.
    /// </summary>
    [TestMethod]
    public void BranchBackReaches128Bytes()
    {
        for (int distance = 126; distance < 131; distance++)
        {
            var method = CreateMethod(il =>
            {
                var target = il.DefineLabel();
                il.MarkLabel(target);

                // the other instructions take 6 bytes, and the branch 2
                EmitNops(il, distance - 8);
                il.EmitLdarg(0);
                il.Emit(OpCodes.Ldc_I4_1);
                il.Emit(OpCodes.Sub);
                il.Emit(OpCodes.Dup);
                il.EmitStarg(0);
                il.EmitBrtrue(target);
                EmitReturn(il);
            });

            method.Invoke(null, [3]).Should().Be(7);
            GetBranch(method).Should().Be(distance <= 128 ? "brtrue.s" : "brtrue", "the target is {0} bytes away", distance);
        }
    }

    /// <summary>
    /// The first branch is near enough to its target only because the branches in between are short: 40 times <c>ldarg.0</c> and a branch take 240 bytes with long branches, and
    /// 120 bytes with short ones.
    /// </summary>
    [TestMethod]
    public void BranchIsShortIfOthersMakeItsTargetNear()
    {
        var method = CreateMethod(il =>
        {
            var target = il.DefineLabel();
            il.EmitLdarg(0);
            il.EmitBrtrue(target);

            for (int i = 0; i < 40; i++)
            {
                var next = il.DefineLabel();
                il.EmitLdarg(0);
                il.EmitBrfalse(next);
                il.MarkLabel(next);
            }

            il.MarkLabel(target);
            EmitReturn(il);
        });

        method.Invoke(null, [1]).Should().Be(7);
        ILFormatter.GetInstructionNames(method).Where(i => i.StartsWith("br")).Should().HaveCount(41).And.OnlyContain(i => i.EndsWith(".s"));
    }

    /// <summary>
    /// Only the first 256 locals have an <c>ldloc</c> of 2 bytes, and the others have one of 4 bytes. So 40 times <c>ldloc</c> and <c>pop</c> take 120 or 200 bytes.
    /// </summary>
    /// <param name="count">The number of locals in the method. The last one is loaded.</param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow(256, "brtrue.s")]
    [DataRow(257, "brtrue")]
    public void LengthOfLocalsDependsOnTheirNumber(int count, string expected)
    {
        var method = CreateMethod(il =>
        {
            var locals = Enumerable.Range(0, count).Select(i => il.DeclareLocal(typeof(int))).ToArray();

            var target = il.DefineLabel();
            il.EmitLdarg(0);
            il.EmitBrtrue(target);

            for (int i = 0; i < 40; i++)
            {
                il.Emit(OpCodes.Ldloc, locals[count - 1]);
                il.Emit(OpCodes.Pop);
            }

            il.MarkLabel(target);
            EmitReturn(il);
        });

        method.Invoke(null, [1]).Should().Be(7);
        GetBranch(method).Should().Be(expected);
    }

    /// <summary>
    /// Every branch that the compiler writes has a short form.
    /// </summary>
    [TestMethod]
    public void CompiledMethodsHaveShortBranches()
    {
        var names = type.GetMethods(BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly).SelectMany(ILFormatter.GetInstructionNames).ToHashSet();

        string[] branches = ["br", "brfalse", "brtrue", "beq", "bge", "bgt", "ble", "blt", "bne.un", "bge.un", "bgt.un", "ble.un", "blt.un"];
        names.Should().Contain(branches.Select(i => i + ".s"));
        names.Should().NotContain(branches);

        // the generator adds a long leave to the end of every try block
        names.Should().Contain("leave.s");
    }

    /// <summary>
    /// The short branches are taken for the same numbers as the long ones.
    /// </summary>
    /// <param name="a"></param>
    /// <param name="b"></param>
    /// <param name="expected">The comparisons of the two numbers that are true.</param>
    [TestMethod]
    [DataRow(1, 2, "!= < <=")]
    [DataRow(2, 2, "== <= >=")]
    [DataRow(3, 2, "!= > >=")]
    [DataRow(-1, 1, "!= < <=")]
    [DataRow(1, -1, "!= > >=")]
    [DataRow(0, 0, "== <= >=")]
    public void ShortBranchesCompareNumbers(int a, int b, string expected)
    {
        Invoke("compareInts", a, b).Should().Be(expected);
        Invoke("compareLongs", (long)a << 32, (long)b << 32).Should().Be(expected);
        Invoke("compareFloats", (float)a, (float)b).Should().Be(expected);
        Invoke("compareDoubles", (double)a, (double)b).Should().Be(expected);
    }

    /// <summary>
    /// NaN is different from every number, and neither less nor greater.
    /// </summary>
    /// <param name="a"></param>
    /// <param name="b"></param>
    [TestMethod]
    [DataRow(double.NaN, 1)]
    [DataRow(1, double.NaN)]
    [DataRow(double.NaN, double.NaN)]
    public void ShortBranchesCompareNaN(double a, double b)
    {
        Invoke("compareFloats", (float)a, (float)b).Should().Be("!=");
        Invoke("compareDoubles", a, b).Should().Be("!=");
    }

    /// <summary>
    /// Short branches also compare with null, lead back to the beginning of a loop, and leave try blocks.
    /// </summary>
    [TestMethod]
    public void OtherShortBranchesReachTheirTarget()
    {
        Invoke("compareWithNull", [null]).Should().Be("==");
        Invoke("compareWithNull", "text").Should().Be("!=");
        Invoke("countWithLoop", 5).Should().Be(5);
        Invoke("leaveTryBlock", 0).Should().Be(10);
        Invoke("leaveTryBlock", 1).Should().Be(11);
    }

}
