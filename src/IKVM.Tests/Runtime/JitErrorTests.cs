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

        var lines = ILFormatter.Format(GetMethod(name), type, offset => -1).Split('\n');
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
