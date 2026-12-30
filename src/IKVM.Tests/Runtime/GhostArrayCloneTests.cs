using System;
using System.Reflection;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// For .NET an array of a ghost interface, such as <c>CharSequence[]</c>, is an array of objects, and IKVM notes for each
/// one what it is for Java. These tests clone such arrays in the ways Java code can. The clone has to have the same class
/// as the array.
/// </summary>
[TestClass]
public class GhostArrayCloneTests
{

    /// <summary>
    /// Name of the Java class.
    /// </summary>
    const string ClassName = "GhostArrayCloneTest";

    /// <summary>
    /// The methods of this class each clone an array and return the clone.
    /// </summary>
    const string Source = """
        import java.io.Serializable;
        import java.lang.invoke.MethodHandle;
        import java.lang.invoke.MethodHandles;
        import java.lang.invoke.MethodType;
        import java.lang.reflect.Method;
        import java.util.Arrays;
        import java.util.function.UnaryOperator;

        public class GhostArrayCloneTest {

            interface Text extends CharSequence {
            }

            public static CharSequence[] copy(CharSequence[] array) {
                CharSequence[] copy = array.clone();
                return copy;
            }

            static <T> T[] copyOfAny(T[] array) {
                return array.clone();
            }

            // the variable has the type of the array

            public static Object charSequences() {
                return copy(new CharSequence[1]);
            }

            public static Object serializables() {
                Serializable[] copy = new Serializable[1].clone();
                return copy;
            }

            public static Object cloneables() {
                Cloneable[] copy = new Cloneable[1].clone();
                return copy;
            }

            public static Object arraysOfCharSequences() {
                CharSequence[][] copy = new CharSequence[1][].clone();
                return copy;
            }

            public static Object cloneOfClone() {
                CharSequence[] copy = new CharSequence[1].clone().clone();
                return copy;
            }

            public static Object methodReference() {
                UnaryOperator<CharSequence[]> clone = CharSequence[]::clone;
                return clone.apply(new CharSequence[1]);
            }

            // the variable has another type that takes the array

            public static Object asObjects() {
                Object[] array = new CharSequence[1];
                return array.clone();
            }

            public static Object asTypeVariable() {
                return copyOfAny(new CharSequence[1]);
            }

            public static Object arraysAsObjects() {
                Object[] array = new CharSequence[1][];
                return array.clone();
            }

            public static Object arraysAsArraysOfObjects() {
                Object[][] array = new CharSequence[1][];
                return array.clone();
            }

            public static Object arraysAsSerializables() {
                Serializable[] array = new CharSequence[1][];
                return array.clone();
            }

            // the array is no array of a ghost interface, although the variable could hold one

            public static Object objects() {
                return copyOfAny(new Object[1]);
            }

            public static Object strings() {
                return copy(new String[1]);
            }

            public static Object texts() {
                return copy(new Text[1]);
            }

            public static Object arraysOfInts() {
                Cloneable[] array = new int[1][];
                return array.clone();
            }

            // the code that clones the array is in the class library

            public static Object arraysAsList() {
                return Arrays.asList(new CharSequence[1]).toArray();
            }

            public static Object reflection() throws Exception {
                Method clone = Object.class.getDeclaredMethod("clone");
                clone.setAccessible(true);
                return clone.invoke((Object) new CharSequence[1]);
            }

            public static Object handleOfReflectedMethod() throws Throwable {
                Method clone = Object.class.getDeclaredMethod("clone");
                clone.setAccessible(true);
                return MethodHandles.lookup().unreflect(clone).invoke((Object) new CharSequence[1]);
            }

            // the runtime creates the code that clones the array

            public static Object handleForCharSequences() throws Throwable {
                MethodHandle clone = MethodHandles.lookup().findVirtual(CharSequence[].class, "clone", MethodType.methodType(Object.class));
                return clone.invoke(new CharSequence[1]);
            }

            public static Object handleForObjects() throws Throwable {
                MethodHandle clone = MethodHandles.lookup().findVirtual(Object[].class, "clone", MethodType.methodType(Object.class));
                return clone.invoke((Object[]) new CharSequence[1]);
            }

            /**
             * Returns the name of the first method in the stack trace of the exception.
             */
            public static String throwsNullPointerException() {
                CharSequence[] array = null;
                try {
                    array.clone();
                    return "no exception";
                } catch (NullPointerException e) {
                    return e.getStackTrace()[0].getMethodName();
                }
            }

        }
        """;

    /// <summary>
    /// The compiled Java class.
    /// </summary>
    static Type type;

    /// <summary>
    /// Compiles the Java class. The runtime compiles its methods when they are used.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source)]);
        compiler.Compile();
        type = global::ikvm.runtime.Util.getRuntimeTypeFromClass(compiler.GetClass(ClassName));
    }

    /// <summary>
    /// Calls a method of the Java class.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="args"></param>
    /// <returns></returns>
    static object Invoke(string name, params object[] args) => type.GetMethod(name, BindingFlags.Public | BindingFlags.Static).Invoke(null, args);

    /// <summary>
    /// Gets the name of the class that Java code sees for an object.
    /// </summary>
    /// <param name="o"></param>
    /// <returns></returns>
    static string GetClassName(object o) => global::ikvm.runtime.Util.getClassFromObject(o).getName();

    /// <summary>
    /// The clone has the class that the array was created with, whatever the type of the variable is.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("charSequences", "[Ljava.lang.CharSequence;")]
    [DataRow("serializables", "[Ljava.io.Serializable;")]
    [DataRow("cloneables", "[Ljava.lang.Cloneable;")]
    [DataRow("arraysOfCharSequences", "[[Ljava.lang.CharSequence;")]
    [DataRow("cloneOfClone", "[Ljava.lang.CharSequence;")]
    [DataRow("methodReference", "[Ljava.lang.CharSequence;")]
    [DataRow("asObjects", "[Ljava.lang.CharSequence;")]
    [DataRow("asTypeVariable", "[Ljava.lang.CharSequence;")]
    [DataRow("arraysAsObjects", "[[Ljava.lang.CharSequence;")]
    [DataRow("arraysAsArraysOfObjects", "[[Ljava.lang.CharSequence;")]
    [DataRow("arraysAsSerializables", "[[Ljava.lang.CharSequence;")]
    [DataRow("objects", "[Ljava.lang.Object;")]
    [DataRow("strings", "[Ljava.lang.String;")]
    [DataRow("texts", "[LGhostArrayCloneTest$Text;")]
    [DataRow("arraysOfInts", "[[I")]
    [DataRow("arraysAsList", "[Ljava.lang.CharSequence;")]
    [DataRow("reflection", "[Ljava.lang.CharSequence;")]
    [DataRow("handleOfReflectedMethod", "[Ljava.lang.CharSequence;")]
    [DataRow("handleForCharSequences", "[Ljava.lang.CharSequence;")]
    [DataRow("handleForObjects", "[Ljava.lang.CharSequence;")]
    public void CloneHasClassOfArray(string method, string expected)
    {
        GetClassName(Invoke(method)).Should().Be(expected);
    }

    /// <summary>
    /// Class files of old compilers name java.lang.Object as the class of the method, also for an array.
    /// </summary>
    /// <param name="element"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("java/lang/CharSequence", "[Ljava.lang.CharSequence;")]
    [DataRow("java/lang/Object", "[Ljava.lang.Object;")]
    [DataRow("java/lang/String", "[Ljava.lang.String;")]
    public void CloneOfObjectClonesArray(string element, string expected)
    {
        var c = new TestClassBuilder("GhostArrayCloneOfObject");
        c.AddMethod("copy", "()Ljava/lang/Object;", 1, 0, (code, handlers) => code
            .Iconst1()
            .Anewarray(c.Class(element))
            .InvokeVirtual(c.Constants.GetOrAddMethodref("java/lang/Object", "clone", "()Ljava/lang/Object;"))
            .Areturn());

        GetClassName(c.Load().GetRuntimeType().GetMethod("copy").Invoke(null, null)).Should().Be(expected);
    }

    /// <summary>
    /// Only an array that may be an array of a ghost interface is cloned by the helper, because that takes longer.
    /// </summary>
    /// <param name="array"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("[Ljava/lang/CharSequence;", "call System.Object IKVM.Runtime.ByteCodeHelper::clone_ghost(System.Array)")]
    [DataRow("[Ljava/lang/Object;", "call System.Object IKVM.Runtime.ByteCodeHelper::clone_ghost(System.Array)")]
    [DataRow("[[Ljava/lang/Object;", "call System.Object IKVM.Runtime.ByteCodeHelper::clone_ghost(System.Array)")]
    [DataRow("[Ljava/lang/String;", "callvirt instance System.Object System.Array::Clone()")]
    [DataRow("[I", "callvirt instance System.Object System.Array::Clone()")]
    [DataRow("[[I", "callvirt instance System.Object System.Array::Clone()")]
    public void OnlyArrayThatMayBeGhostArrayIsClonedByHelper(string array, string expected)
    {
        foreach (var declaringClass in new[] { array, "java/lang/Object" })
        {
            var c = new TestClassBuilder("GhostArrayCloneCall");
            c.AddMethod("copy", $"({array})Ljava/lang/Object;", 1, 1, (code, handlers) => code
                .Aload0()
                .InvokeVirtual(c.Constants.GetOrAddMethodref(declaringClass, "clone", "()Ljava/lang/Object;"))
                .Areturn());

            var copy = c.Load().GetRuntimeType().GetMethod("copy");
            ILFormatter.Format(copy, copy.DeclaringType, offset => -1).Should().Contain(expected, "the class of the method is {0}", declaringClass);
        }
    }

    /// <summary>
    /// The clone is an array of its own with the same elements.
    /// </summary>
    [TestMethod]
    public void CloneHasElementsOfArray()
    {
        var array = (object[])global::java.lang.reflect.Array.newInstance(global::java.lang.Class.forName("java.lang.CharSequence"), 2);
        array[0] = "a";
        array[1] = new global::java.lang.StringBuilder("b");

        var clone = (object[])Invoke("copy", (object)array);
        clone.Should().NotBeSameAs(array);
        clone.Should().Equal(array);

        clone[0] = "c";
        array[0].Should().Be("a");
    }

    /// <summary>
    /// The stack trace starts with the method that calls clone, not with a method of the runtime.
    /// </summary>
    [TestMethod]
    public void CloneOfNullThrowsNullPointerException()
    {
        Invoke("throwsNullPointerException").Should().Be("throwsNullPointerException");
    }

}
