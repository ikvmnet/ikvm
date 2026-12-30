using System;
using System.Linq;
using System.Reflection;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Runs intrinsic patterns through the bytecode to IL compiler. The outer finally handlers are compiled once per
    /// exception table entry that targets them, so intrinsics in them are emitted more than once (issue #128).
    /// </summary>
    [TestClass]
    public class CompilerIntrinsicTests
    {

        const string ClassName = "CompilerIntrinsicTest";

        const string Source = """
            import java.lang.reflect.Field;

            public class CompilerIntrinsicTest {

                static Object o = new Object();

                static void f(int mode) {
                    if (mode == 1) throw new IllegalStateException("ise");
                }

                static Object newObject() {
                    return new Object();
                }

                static String getClassEqualsClassLiteral(Object v, int mode) {
                    StringBuilder sb = new StringBuilder();
                    try {
                        try { f(mode); sb.append("a"); } finally { sb.append("b"); }
                    } catch (RuntimeException e) {
                        sb.append("c");
                    } finally {
                        if (v.getClass() == Object.class) sb.append("o");
                        if (v.getClass() != String.class) sb.append("n");
                    }
                    return sb.toString();
                }

                static void getClassEqualsClassLiteralWithoutCatch() {
                    try { try { System.out.println("body"); } finally { System.out.println("inner"); } }
                    finally { if (o.getClass() == Object.class) System.out.println("fin"); }
                }

                static String getClassEqualsGetClass(String a, Object b, int mode) {
                    StringBuilder sb = new StringBuilder();
                    try {
                        try { f(mode); sb.append("a"); } finally { sb.append("b"); }
                    } catch (RuntimeException e) {
                        sb.append("c");
                    } finally {
                        if (a.getClass() == b.getClass()) sb.append("s");
                        if (a.getClass() != b.getClass()) sb.append("d");
                    }
                    return sb.toString();
                }

                static String unsafeGetObjectWithCheckcast(String[] a, int mode) throws Exception {
                    Field field = sun.misc.Unsafe.class.getDeclaredField("theUnsafe");
                    field.setAccessible(true);
                    sun.misc.Unsafe unsafe = (sun.misc.Unsafe) field.get(null);
                    long offset = unsafe.arrayBaseOffset(String[].class);
                    StringBuilder sb = new StringBuilder();
                    try {
                        try { f(mode); sb.append("a"); } finally { sb.append("b"); }
                    } catch (RuntimeException e) {
                        sb.append("c");
                    } finally {
                        String s = (String) unsafe.getObject(a, offset);
                        sb.append(s);
                        s = (String) unsafe.getObjectVolatile(a, offset);
                        sb.append(s);
                    }
                    return sb.toString();
                }

                static CompilerIntrinsicTest[] newArray() { return new CompilerIntrinsicTest[1]; }

                static void copyInts(int[] a, int i, int[] b, int j, int n) { System.arraycopy(a, i, b, j, n); }
                static void copyBytes(byte[] a, int i, byte[] b, int j, int n) { System.arraycopy(a, i, b, j, n); }
                static void copyLongs(long[] a, int i, long[] b, int j, int n) { System.arraycopy(a, i, b, j, n); }
                static void copyStrings(String[] a, int i, String[] b, int j, int n) { System.arraycopy(a, i, b, j, n); }
                static void copyObjects(Object[] a, int i, Object[] b, int j, int n) { System.arraycopy(a, i, b, j, n); }
                static void copyAnything(Object a, int i, Object b, int j, int n) { System.arraycopy(a, i, b, j, n); }

                static String copyWhatFits(Object a, Object[] b) {
                    try { System.arraycopy(a, 0, b, 0, 3); } catch (ArrayStoreException e) { return java.util.Arrays.toString(b); }
                    return "everything";
                }

                @SuppressWarnings("finally")
                static String throwNewInFinally(int mode) {
                    StringBuilder sb = new StringBuilder();
                    try {
                        try {
                            try { f(mode); sb.append("a"); } finally { sb.append("b"); }
                        } catch (IllegalStateException e) {
                            sb.append("c");
                        } finally {
                            throw new IllegalArgumentException("iae");
                        }
                    } catch (IllegalArgumentException e) {
                        sb.append(e.getMessage());
                    }
                    return sb.toString();
                }

            }
            """;

        static Type type;

        [ClassInitialize]
        public static void ClassInitialize(TestContext context)
        {
            var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source)]);
            compiler.Compile();
            type = LoadedClass.Load(ClassName, compiler.GetClassBytes(ClassName)).GetRuntimeType();
        }

        static object Invoke(string name, params object[] args)
        {
            try
            {
                return type.GetMethod(name, BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, args);
            }
            catch (TargetInvocationException e)
            {
                throw e.InnerException;
            }
        }

        [TestMethod]
        public void GetClassEqualsClassLiteralInNestedFinally()
        {
            Invoke("getClassEqualsClassLiteralWithoutCatch");
        }

        [DataTestMethod]
        [DataRow(0)]
        [DataRow(1)]
        public void GetClassEqualsClassLiteralInNestedFinallyWithCatch(int mode)
        {
            var prefix = mode == 0 ? "ab" : "bc";
            // Java's new Object() creates an instance of java.lang.Object, which shadows System.Object
            Invoke("getClassEqualsClassLiteral", Invoke("newObject"), mode).Should().Be(prefix + "on");
            // a raw System.Object is a cli.System.Object, not a java.lang.Object
            Invoke("getClassEqualsClassLiteral", new object(), mode).Should().Be(prefix + "n");
            Invoke("getClassEqualsClassLiteral", "s", mode).Should().Be(prefix);
            Invoke("getClassEqualsClassLiteral", new java.util.ArrayList(), mode).Should().Be(prefix + "n");
        }

        [DataTestMethod]
        [DataRow(0)]
        [DataRow(1)]
        public void GetClassEqualsGetClassInNestedFinally(int mode)
        {
            var prefix = mode == 0 ? "ab" : "bc";
            Invoke("getClassEqualsGetClass", "x", "y", mode).Should().Be(prefix + "s");
            Invoke("getClassEqualsGetClass", "x", new java.lang.StringBuilder("y"), mode).Should().Be(prefix + "d");
        }

        [DataTestMethod]
        [DataRow(0)]
        [DataRow(1)]
        public void UnsafeGetObjectWithCheckcastInNestedFinally(int mode)
        {
            var prefix = mode == 0 ? "ab" : "bc";
            Invoke("unsafeGetObjectWithCheckcast", new[] { "x" }, mode).Should().Be(prefix + "xx");
        }

        /// <summary>
        /// The type is the one that objects have. An array type that is made from a TypeBuilder has no objects.
        /// </summary>
        [TestMethod]
        public void InstanceTypeOfArray()
        {
            var array = Invoke("newArray");
            global::ikvm.runtime.Util.getInstanceTypeFromClass(global::ikvm.runtime.Util.getClassFromObject(array)).Should().BeSameAs(array.GetType());
        }

        /// <summary>
        /// Gets two arrays for each method that copies one: the first is filled, and the second has as many components.
        /// </summary>
        /// <param name="length"></param>
        /// <returns></returns>
        static (string Method, Array Source, Array Destination)[] GetArraysToCopy(int length)
        {
            var numbers = Enumerable.Range(1, length);
            var strings = numbers.Select(i => i.ToString()).ToArray();
            return
            [
                ("copyInts", numbers.ToArray(), new int[length]),
                ("copyBytes", numbers.Select(i => (byte)i).ToArray(), new byte[length]),
                ("copyLongs", numbers.Select(i => (long)i).ToArray(), new long[length]),
                ("copyStrings", strings, new string[length]),
                ("copyObjects", strings, new string[length]),
                ("copyObjects", strings, new object[length]),
                ("copyObjects", strings.ToArray<object>(), new string[length]),
                ("copyAnything", numbers.ToArray(), new int[length]),
                ("copyAnything", strings, new object[length]),
            ];
        }

        /// <summary>
        /// Copies all components but the first. Two objects are copied one after the other, and 199 at once.
        /// </summary>
        /// <param name="length"></param>
        [TestMethod]
        [DataRow(3)]
        [DataRow(200)]
        public void ArrayIsCopied(int length)
        {
            foreach (var (method, source, destination) in GetArraysToCopy(length))
            {
                Invoke(method, source, 1, destination, 0, length - 1);
                destination.Cast<object>().Should().Equal(source.Cast<object>().Skip(1).Append(destination.GetValue(length - 1)), method);
                destination.GetValue(length - 1).Should().Be(destination is int[] or byte[] or long[] ? 0 : null, method);
            }
        }

        /// <summary>
        /// The destination is not modified then, not even where there is a component in both arrays.
        /// </summary>
        /// <param name="from"></param>
        /// <param name="to"></param>
        /// <param name="length"></param>
        [TestMethod]
        [DataRow(0, 0, 4)]
        [DataRow(0, 0, 101)]
        [DataRow(1, 0, 3)]
        [DataRow(0, 1, 3)]
        [DataRow(1, 0, int.MaxValue)]
        [DataRow(-1, 0, 1)]
        [DataRow(0, -1, 0)]
        [DataRow(4, 0, 0)]
        [DataRow(0, 0, -1)]
        public void NothingIsCopiedIfPartIsOutsideOfArray(int from, int to, int length)
        {
            foreach (var (method, source, destination) in GetArraysToCopy(3))
            {
                FluentActions.Invoking(() => Invoke(method, source, from, destination, to, length)).Should().Throw<global::java.lang.ArrayIndexOutOfBoundsException>(method);
                destination.Cast<object>().Should().OnlyContain(i => i == null || Convert.ToInt32(i) == 0, method);
            }
        }

        /// <summary>
        /// Both parts are in one array and overlap, as when an ArrayList inserts an element. No component is overwritten before it has been copied.
        /// </summary>
        /// <param name="length"></param>
        [TestMethod]
        [DataRow(4)]
        [DataRow(200)]
        public void OverlappingPartsOfOneArray(int length)
        {
            var array = Enumerable.Range(0, length).Select(i => (object)i.ToString()).ToArray();
            var expected = array.Take(1).Concat(array.Take(length - 1)).ToArray();
            Invoke("copyObjects", array, 0, array, 1, length - 1);
            array.Should().Equal(expected);
        }

        /// <summary>
        /// Java copies up to the first component that doesn't fit.
        /// </summary>
        [TestMethod]
        public void ComponentThatDoesNotFit()
        {
            Invoke("copyWhatFits", new object[] { "a", new java.lang.Object(), "c" }, new string[3]).Should().Be("[a, null, null]");
            Invoke("copyWhatFits", new[] { "a", "b", "c" }, new object[3]).Should().Be("everything");
            Invoke("copyWhatFits", new int[3], new object[3]).Should().Be("[null, null, null]");
        }

        [DataTestMethod]
        [DataRow(0)]
        [DataRow(1)]
        public void ThrowNewInNestedFinally(int mode)
        {
            var prefix = mode == 0 ? "ab" : "bc";
            Invoke("throwNewInFinally", mode).Should().Be(prefix + "iae");
        }

    }

}
