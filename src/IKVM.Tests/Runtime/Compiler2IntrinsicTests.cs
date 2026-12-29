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

    static UseCompiler2 compiler;
    static System.Type type;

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
