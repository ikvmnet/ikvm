using System.Reflection;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The tests of <see cref="CompilerIntrinsicTests"/> with the second compiler, and a few about code that only this one writes.
/// </summary>
[TestClass]
public class Compiler2IntrinsicTests : CompilerIntrinsicTests
{

    const string Source2 = """
        import java.util.concurrent.atomic.AtomicReferenceFieldUpdater;

        public class CompilerIntrinsicTest2 {

            volatile CharSequence text;

            static String updateGhost() {
                AtomicReferenceFieldUpdater<CompilerIntrinsicTest2, CharSequence> updater = AtomicReferenceFieldUpdater.newUpdater(CompilerIntrinsicTest2.class, CharSequence.class, "text");
                CompilerIntrinsicTest2 o = new CompilerIntrinsicTest2();
                return updater.compareAndSet(o, null, "a") + " " + updater.getAndSet(o, "b") + " " + o.text;
            }

            static sun.misc.Unsafe unsafe() throws Exception {
                java.lang.reflect.Field field = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
                field.setAccessible(true);
                return (sun.misc.Unsafe) field.get(null);
            }

            static String useUnsafeOften() throws Exception {
                sun.misc.Unsafe unsafe = unsafe();
                Object[] a = new Object[1];
                long first = unsafe.arrayBaseOffset(Object[].class);
                boolean b = unsafe.compareAndSwapObject(a, first, null, "a");
                b &= unsafe.compareAndSwapObject(a, first, "a", "b");
                b &= unsafe.compareAndSwapObject(a, first, "b", "c");
                b &= unsafe.compareAndSwapObject(a, first, "c", "d");
                b &= unsafe.compareAndSwapObject(a, first, "d", "e");
                b &= unsafe.compareAndSwapObject(a, first, "e", "f");
                return b + " " + a[0];
            }

            static int length(CharSequence s) { return s.length(); }

            static int passGhosts(String s) {
                return length(s) + length(s) + length(s) + length(s) + length(s) + length(s) + length(s) + length(s);
            }

        }
        """;

    /// <summary>
    /// A class that the bootstrap class loader defines, because the calls of the Unsafe are only replaced in the class library.
    /// </summary>
    const string AtomicSource = """
        import sun.misc.Unsafe;

        public class AtomicOperationsTest {

            static final Unsafe UNSAFE;
            static final long INT, LONG, OBJECT;
            static long moved;

            static {
                try {
                    java.lang.reflect.Field field = Unsafe.class.getDeclaredField("theUnsafe");
                    field.setAccessible(true);
                    UNSAFE = (Unsafe) field.get(null);
                    INT = UNSAFE.objectFieldOffset(AtomicOperationsTest.class.getDeclaredField("i"));
                    LONG = UNSAFE.objectFieldOffset(AtomicOperationsTest.class.getDeclaredField("l"));
                    OBJECT = UNSAFE.objectFieldOffset(AtomicOperationsTest.class.getDeclaredField("s"));
                    moved = UNSAFE.objectFieldOffset(AtomicOperationsTest.class.getDeclaredField("i"));
                    moved = UNSAFE.objectFieldOffset(AtomicOperationsTest.class.getDeclaredField("j"));
                } catch (Exception e) {
                    throw new Error(e);
                }
            }

            volatile int i, j;
            volatile long l;
            volatile String s = "a";

            public static String run() {
                AtomicOperationsTest o = new AtomicOperationsTest();
                return UNSAFE.getAndAddInt(o, INT, 5) + " " + o.i + ", "
                    + UNSAFE.getAndSetInt(o, INT, -7) + " " + o.i + ", "
                    + UNSAFE.getAndAddLong(o, LONG, 1L << 40) + " " + o.l + ", "
                    + UNSAFE.getAndSetLong(o, LONG, -9) + " " + o.l + ", "
                    + UNSAFE.getAndSetObject(o, OBJECT, "b") + " " + o.s;
            }

            public static String runWithMovedOffset() {
                AtomicOperationsTest o = new AtomicOperationsTest();
                return UNSAFE.getAndSetInt(o, moved, 1) + " " + o.i + " " + o.j;
            }

        }
        """;

    static UseCompiler2 compiler;
    static System.Type type;
    static global::java.lang.Class atomicClass;

    /// <summary>
    /// Turns the second compiler on before the classes of the tests are loaded.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize2(TestContext context)
    {
        compiler = new UseCompiler2();
        ClassInitialize(context);

        var javac = new InMemoryCompiler([new InMemoryCodeUnit("CompilerIntrinsicTest2", Source2)]);
        javac.Compile();
        type = LoadedClass.Load("CompilerIntrinsicTest2", javac.GetClassBytes("CompilerIntrinsicTest2")).GetRuntimeType();

        javac = new InMemoryCompiler([new InMemoryCodeUnit("AtomicOperationsTest", AtomicSource)]);
        javac.Compile();
        var bytes = javac.GetClassBytes("AtomicOperationsTest");
        var field = ((global::java.lang.Class)typeof(global::sun.misc.Unsafe)).getDeclaredField("theUnsafe");
        field.setAccessible(true);
        atomicClass = ((global::sun.misc.Unsafe)field.get(null)).defineClass("AtomicOperationsTest", bytes, 0, bytes.Length, null, null);
    }

    /// <summary>
    /// Turns the second compiler off again, if it was off before.
    /// </summary>
    [ClassCleanup(ClassCleanupBehavior.EndOfClass)]
    public static void ClassCleanup2() => compiler.Dispose();

    /// <summary>
    /// Gets a method of the second class.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    static MethodInfo GetMethod(string name) => type.GetMethod(name, BindingFlags.DeclaredOnly | BindingFlags.NonPublic | BindingFlags.Static);

    /// <summary>
    /// A field of a ghost interface has a value type, which can't be exchanged like an object.
    /// </summary>
    [TestMethod]
    public void GhostFieldIsUpdatedAtomically()
    {
        GetMethod("updateGhost").Invoke(null, []).Should().Be("true a b");
    }

    /// <summary>
    /// The code of an intrinsic method uses the local variables of the one before.
    /// </summary>
    [TestMethod]
    public void IntrinsicsShareLocalVariables()
    {
        var method = GetMethod("useUnsafeOften");
        method.Invoke(null, []).Should().Be("true f");
        method.GetMethodBody().LocalVariables.Count.Should().BeLessThan(16);
    }

    /// <summary>
    /// The operations return what was in the field before.
    /// </summary>
    [TestMethod]
    public void FieldsAreChangedAtomically()
    {
        atomicClass.getMethod("run").invoke(null).Should().Be("0 5, 5 -7, 0 1099511627776, 1099511627776 -9, a b");
    }

    /// <summary>
    /// A static field gets the offset of one field first, and then that of another one.
    /// </summary>
    [TestMethod]
    public void OffsetThatIsStoredTwice()
    {
        atomicClass.getMethod("runWithMovedOffset").invoke(null).Should().Be("0 0 1");
    }

    /// <summary>
    /// The conversions of the arguments to a ghost interface use the same local variables.
    /// </summary>
    [TestMethod]
    public void GhostArgumentsShareLocalVariables()
    {
        var method = GetMethod("passGhosts");
        method.Invoke(null, ["abc"]).Should().Be(24);
        method.GetMethodBody().LocalVariables.Count.Should().BeLessThan(6);
    }

}
