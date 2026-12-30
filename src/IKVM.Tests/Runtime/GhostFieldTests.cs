using System;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using sun.misc;

namespace IKVM.Tests.Runtime;

/// <summary>
/// For .NET a field of a ghost interface, such as <c>CharSequence</c>, holds a value type with the object in it. These tests load and store
/// such fields in the ways that treat every field as one of objects: with <see cref="Unsafe"/>, which serialization uses, with method handles
/// and with updaters. Fields of .NET's own value types go the same ways.
/// </summary>
[TestClass]
public class GhostFieldTests
{

    /// <summary>
    /// Name of the Java class with the fields.
    /// </summary>
    const string ClassName = "GhostFieldTest";

    /// <summary>
    /// A class with fields of ghost interfaces, and one with an updater for each of them.
    /// </summary>
    const string Source = """
        import java.io.ByteArrayInputStream;
        import java.io.ByteArrayOutputStream;
        import java.io.ObjectInputStream;
        import java.io.ObjectOutputStream;
        import java.io.Serializable;
        import java.lang.invoke.MethodHandle;
        import java.lang.invoke.MethodHandles;
        import java.util.Date;
        import java.util.concurrent.atomic.AtomicReferenceFieldUpdater;

        public class GhostFieldTest implements Serializable {

            public CharSequence charSequence = new StringBuilder("plain");
            public final CharSequence finalCharSequence = new StringBuilder("final");
            public volatile CharSequence volatileCharSequence = new StringBuilder("volatile");
            public Serializable serializable = new Date(1);
            public Cloneable cloneable = new Date(2);
            public CharSequence empty;

            public static CharSequence staticCharSequence = new StringBuilder("static");
            public static final CharSequence staticFinalCharSequence = new StringBuilder("static final");
            public static volatile CharSequence staticVolatileCharSequence = new StringBuilder("static volatile");

            /** Loads a field with a method handle. */
            public static Object load(GhostFieldTest o, String name) throws Throwable {
                MethodHandle getter = MethodHandles.lookup().unreflectGetter(GhostFieldTest.class.getField(name));
                return getter.type().parameterCount() == 0 ? getter.invoke() : getter.invoke(o);
            }

            /** Stores into a field with a method handle. */
            public static void store(GhostFieldTest o, String name, Object value) throws Throwable {
                MethodHandle setter = MethodHandles.lookup().unreflectSetter(GhostFieldTest.class.getField(name));
                if (setter.type().parameterCount() == 1)
                    setter.invoke(value);
                else
                    setter.invoke(o, value);
            }

            /** Serializes an object and reads it back. */
            static Object copy(Object o) throws Exception {
                ByteArrayOutputStream bytes = new ByteArrayOutputStream();
                ObjectOutputStream out = new ObjectOutputStream(bytes);
                out.writeObject(o);
                out.close();
                return new ObjectInputStream(new ByteArrayInputStream(bytes.toByteArray())).readObject();
            }

            public static String copyFields() throws Exception {
                GhostFieldTest o = (GhostFieldTest) copy(new GhostFieldTest());
                return o.charSequence + ", " + o.finalCharSequence + ", " + o.volatileCharSequence + ", " + ((Date) o.serializable).getTime() + ", " + ((Date) o.cloneable).getTime() + ", " + o.empty;
            }

            /** The values of its field go through a property, as those of a public final field in an assembly of ikvmc. */
            static class Property implements Serializable {
                @ikvm.lang.Property(get = "getText", set = "setText")
                private CharSequence text;
                private transient CharSequence value = new StringBuilder("property");

                public CharSequence getText() {
                    return value;
                }

                public void setText(CharSequence text) {
                    value = text;
                }
            }

            public static String copyProperty() throws Exception {
                return String.valueOf(((Property) copy(new Property())).value);
            }

            /** Loads and stores with an updater. The first compareAndSet expects a value that isn't in the field. */
            static <T, V> String update(AtomicReferenceFieldUpdater<T, V> updater, T o, V first, V second) {
                String result = String.valueOf(updater.get(o));
                updater.set(o, first);
                result += ", " + (updater.get(o) == first);
                updater.lazySet(o, second);
                result += ", " + (updater.getAndSet(o, first) == second);
                result += ", " + updater.compareAndSet(o, second, second);
                result += ", " + updater.compareAndSet(o, first, second);
                result += ", " + (updater.get(o) == second);
                return result;
            }

            static class Text {
                volatile CharSequence value;
                static final AtomicReferenceFieldUpdater<Text, CharSequence> UPDATER = AtomicReferenceFieldUpdater.newUpdater(Text.class, CharSequence.class, "value");
            }

            static class Data {
                volatile Serializable value;
                static final AtomicReferenceFieldUpdater<Data, Serializable> UPDATER = AtomicReferenceFieldUpdater.newUpdater(Data.class, Serializable.class, "value");
            }

            static class Copyable {
                volatile Cloneable value;
                static final AtomicReferenceFieldUpdater<Copyable, Cloneable> UPDATER = AtomicReferenceFieldUpdater.newUpdater(Copyable.class, Cloneable.class, "value");
            }

            public static String updateCharSequence() {
                return update(Text.UPDATER, new Text(), "a", new StringBuilder("b"));
            }

            public static String updateSerializable() {
                return update(Data.UPDATER, new Data(), "a", new Date());
            }

            public static String updateCloneable() {
                return update(Copyable.UPDATER, new Copyable(), new Date(), new int[1]);
            }

        }
        """;

    /// <summary>
    /// Gives access to fields by their offset.
    /// </summary>
    static Unsafe u;

    /// <summary>
    /// The compiled Java class.
    /// </summary>
    static java.lang.Class clazz;

    /// <summary>
    /// Compiles the Java class.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        var f = ((java.lang.Class)typeof(Unsafe)).getDeclaredField("theUnsafe");
        f.setAccessible(true);
        u = (Unsafe)f.get(null);

        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, Source)]);
        compiler.Compile();
        clazz = compiler.GetClass(ClassName);
    }

    /// <summary>
    /// Calls a static method of the Java class.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="args"></param>
    /// <returns></returns>
    static object Invoke(string name, params object[] args)
    {
        foreach (var method in clazz.getMethods())
            if (method.getName() == name)
                return method.invoke(null, args);

        throw new MissingMethodException(ClassName, name);
    }

    /// <summary>
    /// Gets the object that <see cref="Unsafe"/> needs for a field.
    /// </summary>
    /// <param name="o"></param>
    /// <param name="field"></param>
    /// <returns></returns>
    static object GetBase(object o, java.lang.reflect.Field field) => java.lang.reflect.Modifier.isStatic(field.getModifiers()) ? u.staticFieldBase(field) : o;

    /// <summary>
    /// Gets the offset that <see cref="Unsafe"/> needs for a field.
    /// </summary>
    /// <param name="field"></param>
    /// <returns></returns>
    static long GetOffset(java.lang.reflect.Field field) => java.lang.reflect.Modifier.isStatic(field.getModifiers()) ? u.staticFieldOffset(field) : u.objectFieldOffset(field);

    /// <summary>
    /// Every method of <see cref="Unsafe"/> that loads an object returns the same one from the field as reflection does.
    /// </summary>
    /// <param name="name"></param>
    [TestMethod]
    [DataRow("charSequence")]
    [DataRow("finalCharSequence")]
    [DataRow("volatileCharSequence")]
    [DataRow("serializable")]
    [DataRow("cloneable")]
    [DataRow("empty")]
    [DataRow("staticCharSequence")]
    [DataRow("staticFinalCharSequence")]
    [DataRow("staticVolatileCharSequence")]
    public void UnsafeLoadsObjectInField(string name)
    {
        var o = clazz.newInstance();
        var field = clazz.getField(name);
        var target = GetBase(o, field);
        var offset = GetOffset(field);

        u.getObject(target, offset).Should().BeSameAs(field.get(o));
        u.getObjectVolatile(target, offset).Should().BeSameAs(field.get(o));
    }

    /// <summary>
    /// Every method of <see cref="Unsafe"/> that stores an object puts it into the field.
    /// </summary>
    /// <param name="name"></param>
    [TestMethod]
    [DataRow("charSequence")]
    [DataRow("finalCharSequence")]
    [DataRow("volatileCharSequence")]
    [DataRow("serializable")]
    [DataRow("empty")]
    [DataRow("staticCharSequence")]
    [DataRow("staticVolatileCharSequence")]
    public void UnsafeStoresObjectInField(string name)
    {
        var o = clazz.newInstance();
        var field = clazz.getField(name);
        var target = GetBase(o, field);
        var offset = GetOffset(field);

        u.putObject(target, offset, null);
        field.get(o).Should().BeNull();

        u.putObject(target, offset, "a");
        field.get(o).Should().Be("a");

        u.putObjectVolatile(target, offset, "b");
        field.get(o).Should().Be("b");

        u.putOrderedObject(target, offset, "c");
        field.get(o).Should().Be("c");

        u.getAndSetObject(target, offset, "d").Should().Be("c");
        field.get(o).Should().Be("d");
    }

    /// <summary>
    /// A method handle that gets a field returns the object in it.
    /// </summary>
    /// <param name="name"></param>
    [TestMethod]
    [DataRow("charSequence")]
    [DataRow("finalCharSequence")]
    [DataRow("volatileCharSequence")]
    [DataRow("serializable")]
    [DataRow("cloneable")]
    [DataRow("empty")]
    [DataRow("staticCharSequence")]
    [DataRow("staticFinalCharSequence")]
    [DataRow("staticVolatileCharSequence")]
    public void MethodHandleLoadsObjectInField(string name)
    {
        var o = clazz.newInstance();
        Invoke("load", o, name).Should().BeSameAs(clazz.getField(name).get(o));
    }

    /// <summary>
    /// A method handle that sets a field puts the object into it.
    /// </summary>
    /// <param name="name"></param>
    [TestMethod]
    [DataRow("charSequence")]
    [DataRow("volatileCharSequence")]
    [DataRow("serializable")]
    [DataRow("staticCharSequence")]
    [DataRow("staticVolatileCharSequence")]
    public void MethodHandleStoresObjectInField(string name)
    {
        var o = clazz.newInstance();
        Invoke("store", o, name, "a");
        clazz.getField(name).get(o).Should().Be("a");
    }

    /// <summary>
    /// Default serialization writes and reads the fields with <see cref="Unsafe"/>.
    /// </summary>
    [TestMethod]
    public void SerializedObjectKeepsFields()
    {
        Invoke("copyFields").Should().Be("plain, final, volatile, 1, 2, null");
    }

    /// <summary>
    /// If a field is behind a property, its value reaches the setter when the object is read back.
    /// </summary>
    [TestMethod]
    public void SerializedObjectKeepsProperty()
    {
        Invoke("copyProperty").Should().Be("property");
    }

    /// <summary>
    /// A class that creates an updater for its own field can be loaded, and the updater works.
    /// </summary>
    /// <param name="method"></param>
    [TestMethod]
    [DataRow("updateCharSequence")]
    [DataRow("updateSerializable")]
    [DataRow("updateCloneable")]
    public void UpdaterChangesField(string method)
    {
        Invoke(method).Should().Be("null, true, true, false, true, true");
    }

    /// <summary>
    /// <see cref="Unsafe"/> boxes the value of a field of a .NET value type when it loads it, and stores the value of a box.
    /// </summary>
    [TestMethod]
    public void UnsafeConvertsValueOfDotNetValueType()
    {
        var o = new DateTimeField { Value = new DateTime(2026, 12, 30) };
        var offset = u.objectFieldOffset(((java.lang.Class)typeof(DateTimeField)).getField(nameof(DateTimeField.Value)));

        u.getObject(o, offset).Should().Be(new DateTime(2026, 12, 30));
        u.putObject(o, offset, new DateTime(2027, 1, 1));
        o.Value.Should().Be(new DateTime(2027, 1, 1));
    }

    /// <summary>
    /// A method handle that gets a field of a .NET value type returns its value in a box.
    /// </summary>
    [TestMethod]
    public void MethodHandleConvertsValueOfDotNetValueType()
    {
        var field = ((java.lang.Class)typeof(DateTime)).getField(nameof(DateTime.MaxValue));
        java.lang.invoke.MethodHandles.publicLookup().unreflectGetter(field).invokeWithArguments().Should().Be(DateTime.MaxValue);
    }

    /// <summary>
    /// .NET's value types aren't serializable in Java, so an object with such a field can't be serialized.
    /// </summary>
    [TestMethod]
    public void SerializingFieldOfDotNetValueTypeThrows()
    {
        var stream = new java.io.ObjectOutputStream(new java.io.ByteArrayOutputStream());
        stream.Invoking(s => s.writeObject(new DateTimeField())).Should().Throw<java.io.NotSerializableException>().WithMessage("cli.System.DateTime");
    }

}
