using System;

using FluentAssertions;

using java.lang;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using sun.misc;

namespace IKVM.Tests.Java.sun.misc;

/// <summary>
/// For Java a field whose type is a value type of .NET holds an object. <see cref="Unsafe"/> puts it into a box when it loads the field and takes it out of the
/// box when it stores.
/// </summary>
[TestClass]
public class UnsafeValueTypeFieldTests
{

    /// <summary>
    /// The fields.
    /// </summary>
    class ValueTypeTestObject
    {

        /// <summary>
        /// A field of an object.
        /// </summary>
        public DateTime field = First;

        /// <summary>
        /// A static field.
        /// </summary>
        public static DateTime staticField = First;

        /// <summary>
        /// A static field that can only be loaded.
        /// </summary>
        public static readonly DateTime readonlyField = First;

    }

    /// <summary>
    /// The value that the fields have first.
    /// </summary>
    static readonly DateTime First = new DateTime(2001, 2, 3);

    /// <summary>
    /// The value that the tests store.
    /// </summary>
    static readonly DateTime Second = new DateTime(2004, 5, 6);

    /// <summary>
    /// Gives access to the fields.
    /// </summary>
    static readonly Unsafe u;

    /// <summary>
    /// Initializes the static instance.
    /// </summary>
    static UnsafeValueTypeFieldTests()
    {
        var f = ((Class)typeof(Unsafe)).getDeclaredField("theUnsafe");
        f.setAccessible(true);
        u = (Unsafe)f.get(null);
    }

    /// <summary>
    /// Every load returns the value in the field.
    /// </summary>
    [TestMethod]
    public void LoadsValue()
    {
        var o = new ValueTypeTestObject();
        var f = u.objectFieldOffset(((Class)typeof(ValueTypeTestObject)).getField("field"));
        u.getObject(o, f).Should().Be(First);
        u.getObjectVolatile(o, f).Should().Be(First);

        var r = ((Class)typeof(ValueTypeTestObject)).getField("readonlyField");
        u.getObject(u.staticFieldBase(r), u.staticFieldOffset(r)).Should().Be(First);
        u.getObjectVolatile(u.staticFieldBase(r), u.staticFieldOffset(r)).Should().Be(First);
    }

    /// <summary>
    /// Every store puts the value into the field of the object.
    /// </summary>
    /// <param name="method"></param>
    [TestMethod]
    [DataRow("putObject")]
    [DataRow("putObjectVolatile")]
    [DataRow("putOrderedObject")]
    public void StoresValue(string method)
    {
        var o = new ValueTypeTestObject();
        Put(method, o, u.objectFieldOffset(((Class)typeof(ValueTypeTestObject)).getField("field")), Second);
        o.field.Should().Be(Second);
    }

    /// <summary>
    /// Every store puts the value into the static field.
    /// </summary>
    /// <param name="method"></param>
    [TestMethod]
    [DataRow("putObject")]
    [DataRow("putObjectVolatile")]
    [DataRow("putOrderedObject")]
    public void StoresValueInStaticField(string method)
    {
        var f = ((Class)typeof(ValueTypeTestObject)).getField("staticField");
        ValueTypeTestObject.staticField = First;
        Put(method, u.staticFieldBase(f), u.staticFieldOffset(f), Second);
        ValueTypeTestObject.staticField.Should().Be(Second);
    }

    /// <summary>
    /// Such a field can't be compared and exchanged: every load makes a new object, so no object is the expected one.
    /// </summary>
    [TestMethod]
    public void CompareAndSwapThrows()
    {
        var o = new ValueTypeTestObject();
        var f = u.objectFieldOffset(((Class)typeof(ValueTypeTestObject)).getField("field"));
        FluentActions.Invoking(() => u.compareAndSwapObject(o, f, First, Second)).Should().Throw<InternalError>();
        FluentActions.Invoking(() => u.getAndSetObject(o, f, Second)).Should().Throw<InternalError>();
        o.field.Should().Be(First);
    }

    /// <summary>
    /// Calls one of the methods that store.
    /// </summary>
    /// <param name="method"></param>
    /// <param name="o"></param>
    /// <param name="offset"></param>
    /// <param name="value"></param>
    static void Put(string method, object o, long offset, object value)
    {
        switch (method)
        {
            case "putObject":
                u.putObject(o, offset, value);
                break;
            case "putObjectVolatile":
                u.putObjectVolatile(o, offset, value);
                break;
            default:
                u.putOrderedObject(o, offset, value);
                break;
        }
    }

}
