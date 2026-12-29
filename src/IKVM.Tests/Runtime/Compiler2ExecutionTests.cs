using System.Reflection;

using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The tests of <see cref="CompilerExecutionTests"/> with the second compiler, and what only that one does right.
/// </summary>
[TestClass]
public class Compiler2ExecutionTests : CompilerExecutionTests
{

    static UseCompiler2 compiler;

    /// <summary>
    /// Turns the second compiler on before the classes of the tests are loaded.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize2(TestContext context)
    {
        compiler = new UseCompiler2();
        ClassInitialize(context);
    }

    /// <summary>
    /// Turns the second compiler off again, if it was off before.
    /// </summary>
    [ClassCleanup(ClassCleanupBehavior.EndOfClass)]
    public static void ClassCleanup2() => compiler.Dispose();

    const string FinallyAroundLoop = """
        public class FinallyAroundLoop {

            static int rounds, runs;

            static boolean isLastRound() { return rounds-- <= 0; }

            static void f() { throw new IllegalStateException(); }

            public static int run(int n, boolean isPaused) {
                rounds = n;
                runs = 0;
                try {
                    boolean isDone = false;
                    while (!isDone && !isLastRound()) {
                        if (!isPaused) {
                            isDone = true;
                        } else {
                            try { f(); } catch (RuntimeException ignored) { }
                        }
                    }
                } finally { runs++; }
                return runs;
            }

        }
        """;

    /// <summary>
    /// The handler goes on with the loop, which is still inside the outer try block. If it left that block on its
    /// way, the finally block would run each time.
    /// </summary>
    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    [DataRow(3)]
    public void FinallyRunsOnceAroundLoopWithCatch(int rounds)
    {
        var javac = new InMemoryCompiler([new InMemoryCodeUnit(nameof(FinallyAroundLoop), FinallyAroundLoop)]);
        javac.Compile();
        var type = LoadedClass.Load(nameof(FinallyAroundLoop), javac.GetClassBytes(nameof(FinallyAroundLoop))).GetRuntimeType();
        type.GetMethod("run", BindingFlags.Public | BindingFlags.Static).Invoke(null, [rounds, true]).Should().Be(1);
    }

    const string EmptyHandlers = """
        public class EmptyHandlers {

            static void nothing() throws InterruptedException { }

            public static void one() { try { nothing(); } catch (InterruptedException e) { } }
            public static void everything() { try { nothing(); } catch (Throwable e) { } }
            public static void two() { try { nothing(); } catch (InterruptedException e) { } catch (RuntimeException e) { } }

        }
        """;

    /// <summary>
    /// The only thing on the stack in these methods is the exception, which the ILGenerator of .NET 8 doesn't count.
    /// </summary>
    [TestMethod]
    [DataRow("one")]
    [DataRow("everything")]
    [DataRow("two")]
    public void MethodWithNothingOnStackButException(string method)
    {
        var javac = new InMemoryCompiler([new InMemoryCodeUnit(nameof(EmptyHandlers), EmptyHandlers)]);
        javac.Compile();
        var type = LoadedClass.Load(nameof(EmptyHandlers), javac.GetClassBytes(nameof(EmptyHandlers))).GetRuntimeType();
        type.Invoking(t => t.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, null)).Should().NotThrow();
    }

    const string ConditionsWithoutEffect = """
        public class ConditionsWithoutEffect {

            static void work(int x) {
                if (x == 1) throw new IllegalStateException();
                if (x == 2) throw new RuntimeException();
            }

            public static int twoCatchBlocks(int x) {
                int n = 0;
                if (x > 0) n++;
                try { work(x); } catch (IllegalStateException e) { return 1; } catch (RuntimeException e) { return 2; }
                return 3;
            }

            public static int catchAndFinally(int x) {
                int n = 0, result = 3;
                if (x > 0 && x < 9) n++;
                try { work(x); } catch (RuntimeException e) { result = 1; } finally { result += 10; }
                return result;
            }

            public static int inLoop(int x) {
                int n = 0, result = 0;
                do {
                    if (x > 0) { if (x > 1) n++; } else n--;
                    try { work(x); result++; } catch (IllegalStateException e) { result += 10; } catch (RuntimeException e) { result += 100; }
                } while (--x >= 0);
                return result;
            }

        }
        """;

    /// <summary>
    /// Nobody needs the variable that is incremented, so nothing is written for that, and the condition before it leads to the next instruction. Two try
    /// blocks begin there.
    /// </summary>
    [TestMethod]
    [DataRow("twoCatchBlocks", 0, 3)]
    [DataRow("twoCatchBlocks", 1, 1)]
    [DataRow("twoCatchBlocks", 2, 2)]
    [DataRow("catchAndFinally", 0, 13)]
    [DataRow("catchAndFinally", 1, 11)]
    [DataRow("inLoop", 0, 1)]
    [DataRow("inLoop", 2, 111)]
    public void ConditionWithoutEffectBeforeTryBlocks(string method, int argument, int expected)
    {
        var javac = new InMemoryCompiler([new InMemoryCodeUnit(nameof(ConditionsWithoutEffect), ConditionsWithoutEffect)]);
        javac.Compile();
        var type = LoadedClass.Load(nameof(ConditionsWithoutEffect), javac.GetClassBytes(nameof(ConditionsWithoutEffect))).GetRuntimeType();
        type.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, [argument]).Should().Be(expected);
    }

    const string ClassesOfArrays = """
        import java.io.Serializable;

        public class ClassesOfArrays {

            static final Object chars = new CharSequence[1], objects = new Object[1], strings = new String[1], nested = new Serializable[1][1];

            static boolean same(Object a, Object b) { return a.getClass() == b.getClass(); }
            static boolean same(Serializable a, Serializable b) { return a.getClass() == b.getClass(); }
            static boolean same(Cloneable a, Cloneable b) { return a.getClass() == b.getClass(); }
            static boolean same(Object[] a, Object[] b) { return a.getClass() == b.getClass(); }

            public static boolean charsAreObjects() { return chars.getClass() == Object[].class; }
            public static boolean objectsAreChars() { return objects.getClass() == CharSequence[].class; }
            public static boolean nestedAreObjects() { return nested.getClass() == Object[][].class; }
            public static boolean stringsAreObjects() { return strings.getClass() == Object[].class; }
            public static boolean twoObjects() { return same(chars, objects); }
            public static boolean twoSerializables() { return same((Serializable) chars, (Serializable) objects); }
            public static boolean twoCloneables() { return same((Cloneable) chars, (Cloneable) objects); }
            public static boolean twoArrays() { return same((Object[]) chars, (Object[]) objects); }

            public static boolean objectsAreObjects() { return objects.getClass() == Object[].class; }
            public static boolean stringsAreStrings() { return strings.getClass() == String[].class; }
            public static boolean charsAreChars() { return chars.getClass() == CharSequence[].class; }
            public static boolean twoOfTheSame() { return same((Serializable) chars, new CharSequence[2]); }

        }
        """;

    /// <summary>
    /// An array of CharSequence is one of Object for the CLR, and the same with Serializable, Cloneable and Comparable. Java can
    /// tell them apart.
    /// </summary>
    [TestMethod]
    [DataRow("charsAreObjects", false)]
    [DataRow("objectsAreChars", false)]
    [DataRow("nestedAreObjects", false)]
    [DataRow("stringsAreObjects", false)]
    [DataRow("twoObjects", false)]
    [DataRow("twoSerializables", false)]
    [DataRow("twoCloneables", false)]
    [DataRow("twoArrays", false)]
    [DataRow("objectsAreObjects", true)]
    [DataRow("stringsAreStrings", true)]
    [DataRow("charsAreChars", true)]
    [DataRow("twoOfTheSame", true)]
    public void ClassesOfArraysAreToldApart(string method, bool expected)
    {
        var javac = new InMemoryCompiler([new InMemoryCodeUnit(nameof(ClassesOfArrays), ClassesOfArrays)]);
        javac.Compile();
        var type = LoadedClass.Load(nameof(ClassesOfArrays), javac.GetClassBytes(nameof(ClassesOfArrays))).GetRuntimeType();
        type.GetMethod(method, BindingFlags.Public | BindingFlags.Static).Invoke(null, null).Should().Be(expected);
    }

}
