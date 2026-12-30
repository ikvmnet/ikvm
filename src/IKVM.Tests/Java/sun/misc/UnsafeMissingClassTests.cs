using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Tests.Runtime;

using java.lang;
using java.lang.reflect;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using sun.misc;

namespace IKVM.Tests.Java.sun.misc;

/// <summary>
/// Accesses fields whose type is a class that couldn't be found when the class with the fields was compiled, but can be found now. For the compiled class, the
/// type of these fields stays unknown.
/// </summary>
[TestClass]
public class UnsafeMissingClassTests
{

    /// <summary>
    /// Name of the class with the fields.
    /// </summary>
    const string OwnerName = "UnsafeMissingClassOwner";

    /// <summary>
    /// The class with the fields. For .NET, the last one is a property.
    /// </summary>
    const string OwnerSource = """
        public class UnsafeMissingClassOwner {

            public UnsafeMissingClass field;
            public static UnsafeMissingClass staticField;

            @ikvm.lang.Property(get = "getProperty", set = "setProperty")
            public static UnsafeMissingClass property;

            static UnsafeMissingClass value;

            public static UnsafeMissingClass getProperty() { return value; }
            public static void setProperty(UnsafeMissingClass newValue) { value = newValue; }

        }
        """;

    /// <summary>
    /// Name of the class that is missing at first.
    /// </summary>
    const string MissingName = "UnsafeMissingClass";

    /// <summary>
    /// The class that is missing at first.
    /// </summary>
    const string MissingSource = "public class UnsafeMissingClass { }";

    /// <summary>
    /// Gives access to the fields.
    /// </summary>
    static readonly Unsafe u;

    /// <summary>
    /// Has the compiled Java classes.
    /// </summary>
    static InMemoryCompiler compiler;

    /// <summary>
    /// The class with the fields.
    /// </summary>
    Class ownerClass;

    /// <summary>
    /// An object of the class with the fields.
    /// </summary>
    object owner;

    /// <summary>
    /// An object of the class that was missing at first.
    /// </summary>
    object value;

    /// <summary>
    /// Initializes the static instance.
    /// </summary>
    static UnsafeMissingClassTests()
    {
        var f = ((Class)typeof(Unsafe)).getDeclaredField("theUnsafe");
        f.setAccessible(true);
        u = (Unsafe)f.get(null);
    }

    /// <summary>
    /// Compiles the Java classes.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        compiler = new InMemoryCompiler([new InMemoryCodeUnit(OwnerName, OwnerSource), new InMemoryCodeUnit(MissingName, MissingSource)]);
        compiler.Compile();
    }

    /// <summary>
    /// Creates an object of the class with the fields before the class loader has the other class.
    /// </summary>
    [TestInitialize]
    public void TestInitialize()
    {
        var loader = new ByteArrayClassLoader();
        ownerClass = loader.Define(OwnerName, compiler.GetClassBytes(OwnerName));
        owner = ownerClass.newInstance();
        value = loader.Define(MissingName, compiler.GetClassBytes(MissingName)).newInstance();
    }

    /// <summary>
    /// Gets what <see cref="Unsafe"/> needs for a field.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    (object Target, long Offset) Find(string name)
    {
        var field = ownerClass.getField(name);
        return Modifier.isStatic(field.getModifiers()) ? (u.staticFieldBase(field), u.staticFieldOffset(field)) : (owner, u.objectFieldOffset(field));
    }

    /// <summary>
    /// Every method that loads, stores or exchanges an object works.
    /// </summary>
    /// <param name="name"></param>
    [TestMethod]
    [DataRow("field")]
    [DataRow("staticField")]
    public void FieldIsAccessible(string name)
    {
        var (target, offset) = Find(name);
        u.putObjectVolatile(target, offset, value);
        u.getObjectVolatile(target, offset).Should().BeSameAs(value);
        u.putOrderedObject(target, offset, null);
        u.compareAndSwapObject(target, offset, null, value).Should().BeTrue();
        u.getAndSetObject(target, offset, null).Should().BeSameAs(value);
        u.putObject(target, offset, value);
        u.getObject(target, offset).Should().BeSameAs(value);
    }

    /// <summary>
    /// A property can't be exchanged, but it can be loaded and stored.
    /// </summary>
    [TestMethod]
    public void PropertyIsAccessible()
    {
        var (target, offset) = Find("property");
        u.putObjectVolatile(target, offset, value);
        u.getObjectVolatile(target, offset).Should().BeSameAs(value);
        u.putObject(target, offset, null);
        u.getObject(target, offset).Should().BeNull();
    }

}
