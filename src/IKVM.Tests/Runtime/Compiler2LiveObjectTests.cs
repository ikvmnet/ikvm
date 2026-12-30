using System;
using System.Linq;
using System.Reflection;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Decoding;
using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Objects that <c>Unsafe.defineAnonymousClass</c> has put in the place of string constants. The class file still calls them strings, and HotSpot never checks
/// whether they are. The second compiler accepts them like HotSpot, but .NET must not take another object for a string.
/// </summary>
[TestClass]
public class Compiler2LiveObjectTests
{

    /// <summary>
    /// After each branch there is a stack map frame, which says that the variable is a String.
    /// </summary>
    const string Source = """
        public class LiveObjects {

            public static Object get(boolean isBranchTaken) {
                String text = "text";
                if (!isBranchTaken) Thread.yield();
                return text;
            }

            public static String getString(boolean isBranchTaken) {
                String text = "text";
                if (!isBranchTaken) Thread.yield();
                return text;
            }

            public static int getLength(boolean isBranchTaken) {
                String text = "text";
                if (!isBranchTaken) Thread.yield();
                return text.length();
            }

            public static Object exchange(boolean isBranchTaken, sun.misc.Unsafe unsafe, String[] array) {
                String text = "text";
                if (!isBranchTaken) Thread.yield();
                return unsafe.getAndSetObject(array, sun.misc.Unsafe.ARRAY_OBJECT_BASE_OFFSET, text);
            }

        }
        """;

    static UseCompiler2 compiler;

    /// <summary>
    /// The only object of its class.
    /// </summary>
    static global::sun.misc.Unsafe theUnsafe;

    /// <summary>
    /// The class file that javac makes of <see cref="Source"/>.
    /// </summary>
    static byte[] bytes;

    /// <summary>
    /// Turns the second compiler on, and compiles the class to bytecode.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        compiler = new UseCompiler2();

        var field = ((java.lang.Class)typeof(global::sun.misc.Unsafe)).getDeclaredField("theUnsafe");
        field.setAccessible(true);
        theUnsafe = (global::sun.misc.Unsafe)field.get(null);

        var javac = new InMemoryCompiler([new InMemoryCodeUnit("LiveObjects", Source)]);
        javac.Compile();
        bytes = javac.GetClassBytes("LiveObjects");
    }

    /// <summary>
    /// Turns the second compiler off again.
    /// </summary>
    [ClassCleanup(ClassCleanupBehavior.EndOfClass)]
    public static void ClassCleanup() => compiler.Dispose();

    /// <summary>
    /// Calls a method of the class, in which an object has taken the place of the only string constant.
    /// </summary>
    /// <param name="replacement">The object.</param>
    /// <param name="method"></param>
    /// <param name="arguments"></param>
    /// <returns></returns>
    static object Invoke(object replacement, string method, params object[] arguments)
    {
        using var classFile = ClassFile.Read(bytes);
        var index = classFile.Constants.Single(i => i.Kind == ConstantKind.String).Slot;
        var replacements = new object[index + 1];
        replacements[index] = replacement;

        var host = new TestClassBuilder("LiveObjectHost").Load();
        var type = global::ikvm.runtime.Util.getRuntimeTypeFromClass(theUnsafe.defineAnonymousClass(host.JavaClass, bytes, replacements));

        try
        {
            return type.GetMethod(method).Invoke(null, arguments);
        }
        catch (TargetInvocationException e)
        {
            throw e.InnerException;
        }
    }

    /// <summary>
    /// The object can be of any class.
    /// </summary>
    /// <param name="isBranchTaken"></param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ObjectAfterBranch(bool isBranchTaken)
    {
        var list = new java.util.ArrayList();

        Invoke(list, "get", isBranchTaken).Should().BeSameAs(list);
    }

    /// <summary>
    /// Another string can be used like the one in the class file.
    /// </summary>
    [TestMethod]
    public void StringAfterBranch()
    {
        var array = new[] { "before" };

        Invoke("other text", "getString", true).Should().Be("other text");
        Invoke("other text", "getLength", true).Should().Be(10);
        Invoke("other text", "exchange", true, theUnsafe, array).Should().Be("before");
        array.Should().Equal("other text");
    }

    /// <summary>
    /// HotSpot would read the object as if it were a string. Here it is a ClassCastException, which is an InvalidCastException for .NET.
    /// </summary>
    [TestMethod]
    public void WrongObjectIsNoString()
    {
        var list = new java.util.ArrayList();

        FluentActions.Invoking(() => Invoke(list, "getString", true)).Should().Throw<InvalidCastException>();
        FluentActions.Invoking(() => Invoke(list, "getLength", true)).Should().Throw<InvalidCastException>();
    }

    /// <summary>
    /// For a string, other code takes the place of getAndSetObject, which doesn't look at it. With this object the method itself has to be called.
    /// </summary>
    [TestMethod]
    public void WrongObjectStaysOutOfStringArray()
    {
        object[] array = new[] { "before" };

        FluentActions.Invoking(() => Invoke(new java.util.ArrayList(), "exchange", true, theUnsafe, array)).Should().Throw<java.lang.InternalError>();
        array[0].Should().Be("before");
    }

}
