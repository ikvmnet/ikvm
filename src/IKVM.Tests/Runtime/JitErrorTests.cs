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
    /// The methods compare a number with 0 twice, and the JIT of .NET 8 and 9 makes one comparison of the two. If the first one is a <c>bne.un</c>, the result is an
    /// unsigned comparison, and negative numbers are greater than 0. That only happens in optimized code. So each method runs so long that .NET optimizes it meanwhile.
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

}
