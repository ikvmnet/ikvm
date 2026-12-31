using System;
using System.Linq;
using System.Reflection;

using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Compiles methods that the JIT of some .NET versions gets wrong if their CIL is written in the obvious way.
/// </summary>
[TestClass]
public class JitErrorTests
{

    const string ClassName = "JitErrorTest";

    const string Source = """
        public class JitErrorTest {

            static int countNegativeLongs(long[] numbers, int times) {
                int count = 0;
                while (times-- > 0)
                    for (long x : numbers) {
                        if (x == 0) continue;
                        if (x > 0) continue;
                        count++;
                    }
                return count;
            }

            // the 0 stands on the left, or javac would write an instruction that has no second operand
            static int countNegativeInts(int[] numbers, int times) {
                int count = 0;
                while (times-- > 0)
                    for (int x : numbers) {
                        if (0 == x) continue;
                        if (x > 0) continue;
                        count++;
                    }
                return count;
            }

            // the JIT makes x == 0 of the first condition
            static int countNegativeIntsAfterSubtraction(int[] numbers, int times) {
                int count = 0;
                while (times-- > 0)
                    for (int x : numbers) {
                        if (x - 5 == -5) continue;
                        if (x > 0) continue;
                        count++;
                    }
                return count;
            }

            static int countNegativeIntsWithSwitch(int[] numbers, int times) {
                int count = 0;
                while (times-- > 0)
                    for (int x : numbers)
                        switch (x) {
                            case 0: break;
                            default: if (x > 0) break; count++;
                        }
                return count;
            }

            static boolean areEqualInts(int a, int b) { return a == b; }

            static boolean areEqualLongs(long a, long b) { return a == b; }

            static boolean areAllEqualInts(int a, int b, int c) { return a == b && b == c; }

            static boolean areAllEqualLongs(long a, long b, long c) { return a == b && b == c; }

            static int countUntilEqual(int a, int b) { int count = 0; do count++; while (++a != b); return count; }

            static void fail(int x) {
                if (x == 1) throw new IllegalStateException();
                if (x == 2) throw new IllegalArgumentException();
            }

            static int emptyIf(int x) {
                if (x > 0) ;
                try { fail(x); } catch (IllegalStateException e) { return 1; } catch (IllegalArgumentException e) { return 2; }
                return 3;
            }

            static int whileWithBreak(int x) {
                while (x > 0) break;
                try { fail(x); } catch (IllegalStateException e) { return 1; } catch (IllegalArgumentException e) { return 2; }
                return 3;
            }

            static int emptyIfBeforeFinally(int x) {
                int result = 3;
                if (x > 0) { } else { }
                try { fail(x); } catch (IllegalStateException e) { result = 1; } catch (IllegalArgumentException e) { result = 2; } finally { result += 10; }
                return result;
            }

            // the loop begins at the try blocks
            static int emptyIfBeforeLoop(int x) {
                int result = 0;
                if (x > 0) ;
                do {
                    try { fail(x); result++; } catch (IllegalStateException e) { result += 10; } catch (IllegalArgumentException e) { result += 100; }
                } while (--x >= 0);
                return result;
            }

            static int emptyIfBeforeOneTry(int x) {
                if (x > 0) ;
                try { fail(x); } catch (IllegalStateException e) { return 1; }
                return 3;
            }

        }
        """;

    static Type type;

    /// <summary>
    /// Compiles the methods for the tests.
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
    /// Gets a method of the compiled class.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    static MethodInfo GetMethod(string name)
    {
        return type.GetMethod(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
    }

    /// <summary>
    /// Gets the names of the CIL instructions of a method, separated by spaces.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    static string GetInstructions(string name)
    {
        // there is a nop for every line with symbols
        if (JVM.EmitSymbols)
            Assert.Inconclusive("The instructions are different with symbols.");

        return GetInstructions(GetMethod(name));
    }

    /// <summary>
    /// Gets the names of the CIL instructions of a method, separated by spaces.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    static string GetInstructions(MethodInfo method)
    {
        var lines = ILFormatter.Format(method, method.DeclaringType, offset => -1).Split('\n');
        return string.Join(" ", lines.Where(i => i.StartsWith("IL_")).Select(i => i.Split(' ')[1]));
    }

    /// <summary>
    /// The methods compare a number with 0 twice, and the JIT makes one comparison of the two. After a <c>bne.un</c>, that is an unsigned one on .NET 8 and 9, and on
    /// .NET 10 before 10.0.10, so negative numbers are greater than 0. That only happens in optimized code. So each method runs so long that .NET optimizes it
    /// meanwhile.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="isLong"></param>
    [TestMethod]
    [DataRow("countNegativeLongs", true)]
    [DataRow("countNegativeInts", false)]
    [DataRow("countNegativeIntsAfterSubtraction", false)]
    [DataRow("countNegativeIntsWithSwitch", false)]
    public void NegativeNumbersAreNotGreaterThanZero(string name, bool isLong)
    {
        const int Times = 100000;
        object numbers = isLong ? new long[] { -5, -1, 0, 1, 7, long.MinValue } : new int[] { -5, -1, 0, 1, 7, int.MinValue };
        GetMethod(name).Invoke(null, [numbers, Times]).Should().Be(3 * Times);
    }

    /// <summary>
    /// The result of a comparison is returned without a branch.
    /// </summary>
    /// <param name="name"></param>
    [TestMethod]
    [DataRow("areEqualInts")]
    [DataRow("areEqualLongs")]
    public void ComparisonIsReturnedWithoutBranch(string name)
    {
        GetInstructions(name).Should().Be("ldarg.0 ldarg.1 ceq ret");
    }

    /// <summary>
    /// The branch after a comparison is short. The two instructions are then shorter than a <c>bne.un</c> with a long branch, so no method gets too long to be inlined.
    /// </summary>
    /// <param name="name"></param>
    [TestMethod]
    [DataRow("areAllEqualInts")]
    [DataRow("areAllEqualLongs")]
    public void BranchAfterComparisonIsShort(string name)
    {
        GetInstructions(name).Should().StartWith("ldarg.0 ldarg.1 ceq brfalse.s ldarg.1 ldarg.2 ceq brfalse.s ");
    }

    /// <summary>
    /// The branch after a comparison is short as well if it leads back to the beginning of a loop.
    /// </summary>
    [TestMethod]
    public void BranchAfterComparisonIsShortIfItLeadsBack()
    {
        GetMethod("countUntilEqual").Invoke(null, [3, 8]).Should().Be(5);
        GetInstructions("countUntilEqual").Should().Contain(" ceq brfalse.s ");
    }

    /// <summary>
    /// A short branch reaches 127 bytes forward and 128 bytes back. In these methods, more and more statements stand between the branch and its target, until it has to be
    /// a long one. If it got long too late, the class couldn't be created.
    /// </summary>
    /// <param name="statement">Adds 1 to <c>r</c>.</param>
    [TestMethod]
    [DataRow("r++;")]
    [DataRow("r += one(r);")]
    [DataRow("number = 1234567890123L; r++;")]
    [DataRow("shared = r; r++;")]
    [DataRow("switch (a) { case 1: case 2: case 3: r++; }")]
    [DataRow("switch (a) { case 1: r++; break; case 1000: r--; }")]
    [DataRow("synchronized (LOCK) { r++; }")]
    [DataRow("try { one(r); } catch (IllegalStateException e) { r = 0; } finally { r++; }")]
    public void BranchAfterComparisonIsLongIfTargetIsFar(string statement)
    {
        const int Count = 40;
        const string FarClassName = "FarBranchTest";

        var statements = Enumerable.Range(0, Count).Select(i => string.Concat(Enumerable.Repeat(statement, i))).ToArray();
        var forward = statements.Select((s, i) => $"static int forward{i}(int a, int b) {{ int r = 0; if (a == b) {{ {s} }} return r; }}");
        var back = statements.Select((s, i) => $"static int back{i}(int a, int b) {{ int r = 0, n = 0; do {{ {s} }} while (++n != b); return r; }}");
        var source = $$"""
            public class {{FarClassName}} {
                static final Object LOCK = new Object();
                static long number;
                static volatile int shared;
                static int one(int x) { return 1; }
                {{string.Join(" ", forward.Concat(back))}}
            }
            """;

        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(FarClassName, source)]);
        compiler.Compile();
        var farType = LoadedClass.Load(FarClassName, compiler.GetClassBytes(FarClassName)).GetRuntimeType();

        for (int i = 0; i < Count; i++)
        {
            var forwardMethod = farType.GetMethod("forward" + i, BindingFlags.NonPublic | BindingFlags.Static);
            forwardMethod.Invoke(null, [1, 1]).Should().Be(i);
            forwardMethod.Invoke(null, [1, 2]).Should().Be(0);

            var backMethod = farType.GetMethod("back" + i, BindingFlags.NonPublic | BindingFlags.Static);
            backMethod.Invoke(null, [1, 3]).Should().Be(3 * i);

            // the first ones have a short branch, and the last ones a long one
            if (i is 0 or Count - 1)
                foreach (var method in new[] { forwardMethod, backMethod })
                    GetInstructions(method).Should().Contain(i == 0 ? " ceq brfalse.s " : " ceq brfalse ");
        }
    }

    /// <summary>
    /// Nothing depends on a condition, so its branch leads to the next instruction, and two try blocks begin there. The JIT of .NET 9 to 11 ends the process then,
    /// unless a <c>nop</c> stands between the branch and its target. The JIT of the other versions compiles both, so this looks at the instructions, too.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="argument"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("emptyIf", 0, 3)]
    [DataRow("emptyIf", 1, 1)]
    [DataRow("emptyIf", 2, 2)]
    [DataRow("whileWithBreak", 0, 3)]
    [DataRow("whileWithBreak", 2, 2)]
    [DataRow("emptyIfBeforeFinally", 0, 13)]
    [DataRow("emptyIfBeforeFinally", 1, 11)]
    [DataRow("emptyIfBeforeLoop", 0, 1)]
    [DataRow("emptyIfBeforeLoop", 2, 111)]
    public void NopStandsBetweenConditionAndTryBlocks(string name, int argument, int expected)
    {
        GetMethod(name).Invoke(null, [argument]).Should().Be(expected);
        GetInstructions(name).Should().Contain(" ble nop ");
    }

    /// <summary>
    /// The <c>nop</c> isn't needed if only one try block begins there.
    /// </summary>
    [TestMethod]
    public void NoNopStandsBeforeOneTryBlock()
    {
        GetInstructions("emptyIfBeforeOneTry").Should().StartWith("ldarg.0 ldc.i4.0 ble ").And.NotContain("nop");
    }

}
