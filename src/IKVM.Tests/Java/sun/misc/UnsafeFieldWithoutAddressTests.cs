using System;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using java.lang;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using sun.misc;

namespace IKVM.Tests.Java.sun.misc;

/// <summary>
/// Accesses fields that have no address for .NET: properties, which have methods instead, and a constant. Here all of them hold a value type, although they are
/// objects for Java.
/// </summary>
[TestClass]
public class UnsafeFieldWithoutAddressTests
{

    /// <summary>
    /// Name of the Java class with the properties.
    /// </summary>
    const string ClassName = "UnsafePropertyTest";

    /// <summary>
    /// A class with two properties. A CharSequence is a value type for .NET, too.
    /// </summary>
    const string Source = """
        public class UnsafePropertyTest {

            @ikvm.lang.Property(get = "getText", set = "setText")
            public static CharSequence textProperty;

            @ikvm.lang.Property(get = "getDate", set = "setDate")
            public static cli.System.DateTime dateProperty;

            static CharSequence text = "first";
            static cli.System.DateTime date;

            public static CharSequence getText() { return text; }
            public static void setText(CharSequence value) { text = value; }

            public static cli.System.DateTime getDate() { return date; }
            public static void setDate(cli.System.DateTime value) { date = value; }

        }
        """;

    /// <summary>
    /// A class with a constant.
    /// </summary>
    class ConstantTestObject
    {

        /// <summary>
        /// An enum is a value type, too. Its constants are numbers for .NET.
        /// </summary>
        public const DayOfWeek constantField = DayOfWeek.Friday;

    }

    /// <summary>
    /// Gives access to the fields.
    /// </summary>
    static readonly Unsafe u;

    /// <summary>
    /// Initializes the static instance.
    /// </summary>
    static UnsafeFieldWithoutAddressTests()
    {
        var f = ((Class)typeof(Unsafe)).getDeclaredField("theUnsafe");
        f.setAccessible(true);
        u = (Unsafe)f.get(null);
    }

    /// <summary>
    /// The Java compiler doesn't know the types of .NET, so it gets a class of the same name instead.
    /// </summary>
    const string DateTimeSource = "package cli.System; public final class DateTime { }";

    /// <summary>
    /// Compiles the Java class with the properties.
    /// </summary>
    /// <returns></returns>
    static Class CompileProperties()
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source), new InMemoryCodeUnit("cli.System.DateTime", DateTimeSource)]);
        compiler.Compile();
        return compiler.GetClass(ClassName);
    }

    /// <summary>
    /// The setter of a property gets the value that is stored, and a load returns what the getter returns.
    /// </summary>
    [TestMethod]
    public void PropertyIsAccessible()
    {
        var clazz = CompileProperties();
        var field = clazz.getField("textProperty");
        var target = u.staticFieldBase(field);
        var offset = u.staticFieldOffset(field);

        u.getObjectVolatile(target, offset).Should().Be("first");
        u.putObjectVolatile(target, offset, "second");
        clazz.getMethod("getText").invoke(null).Should().Be("second");
        u.putOrderedObject(target, offset, "third");
        u.getObjectVolatile(target, offset).Should().Be("third");
    }

    /// <summary>
    /// The setter of a property whose type is a value type of .NET gets the value from the box.
    /// </summary>
    [TestMethod]
    public void PropertyOfValueTypeIsAccessible()
    {
        var clazz = CompileProperties();
        var field = clazz.getField("dateProperty");
        var target = u.staticFieldBase(field);
        var offset = u.staticFieldOffset(field);
        var date = new DateTime(2004, 5, 6);

        u.putObjectVolatile(target, offset, date);
        clazz.getMethod("getDate").invoke(null).Should().Be(date);
        u.getObjectVolatile(target, offset).Should().Be(date);
    }

    /// <summary>
    /// The constant of an enum of .NET is an object for Java.
    /// </summary>
    [TestMethod]
    public void ConstantIsAccessible()
    {
        var field = ((Class)typeof(ConstantTestObject)).getField("constantField");
        u.getObjectVolatile(u.staticFieldBase(field), u.staticFieldOffset(field)).Should().Be(DayOfWeek.Friday);
    }

}
