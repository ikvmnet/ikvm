using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests for lambdas and method references that take or return a .NET value type. Java code sees such a value as an
/// object, so a functional interface with type parameters passes its box, while a method that names the value type in its
/// signature takes and returns the value itself.
/// </summary>
[TestClass]
public class LambdaValueTypeTests
{

    /// <summary>
    /// The class with the cases.
    /// </summary>
    const string Source = """
        import java.io.ByteArrayOutputStream;
        import java.io.NotSerializableException;
        import java.io.ObjectOutputStream;
        import java.io.Serializable;
        import java.util.function.BiFunction;
        import java.util.function.Function;
        import java.util.function.IntFunction;
        import java.util.function.Supplier;
        import java.util.function.ToIntFunction;
        import java.util.function.UnaryOperator;

        import cli.System.DateTime;
        import cli.System.DayOfWeek;
        import cli.System.Decimal;
        import cli.System.IComparable;
        import cli.System.ValueType;

        public class LambdaValueTypeTest {

            // these interfaces have the value type in the signature of their method

            interface DateToText { String apply(DateTime date); }

            interface DateToInt { int apply(DateTime date); }

            interface DateToDate { DateTime apply(DateTime date); }

            interface ObjectToDate { DateTime apply(Object value); }

            interface TicksToDate { DateTime apply(long ticks); }

            interface DateSource { DateTime get(); }

            // the compiler gives this one a bridge method for Step.apply, so a lambda implements one method

            interface Step<T> { T apply(T value); }

            interface DateStep extends Step<DateTime> { DateTime apply(DateTime date); }

            // this one inherits two methods that a lambda has to implement, one of them with the value type

            interface DateBoth extends Step<DateTime>, DateToDate { }

            static final DateTime DATE = new DateTime(2026, 12, 29);

            final DateTime field;

            LambdaValueTypeTest(DateTime date) { field = date; }

            public String toString() { return "field " + field.get_Day(); }

            static DateTime date() { return DATE; }

            static DateTime nextDay(DateTime date) { return date.AddDays(1); }

            static String day(DateTime date) { return "day " + date.get_Day(); }

            String dayOfInstanceMethod(DateTime date) { return "day " + date.get_Day(); }

            static String dayOfObject(Object date) { return date == null ? "null" : "object " + ((DateTime) date).get_Day(); }

            static String dayOfValueType(ValueType date) { return "value type " + ((DateTime) date).get_Day(); }

            static String dayOfInterface(IComparable date) { return "interface " + ((DateTime) date).get_Day(); }

            static String mixed(int first, DateTime date, double number, Decimal decimal) { return first + " " + date.get_Day() + " " + number + " " + Decimal.ToInt32(decimal); }

            static <T> T same(T value) { return value; }

            @SuppressWarnings("unchecked")
            static <T> T cast(Object value) { return (T) value; }

            // arguments

            public static Object lambda(boolean run) {
                Function<DateTime, DateTime> f = date -> date.AddDays(1);
                return run ? f.apply(DATE).get_Day() : f;
            }

            public static Object staticMethod(boolean run) {
                Function<DateTime, String> f = LambdaValueTypeTest::day;
                return run ? f.apply(DATE) : f;
            }

            public static Object instanceMethod(boolean run) {
                Function<DateTime, String> f = new LambdaValueTypeTest(DATE)::dayOfInstanceMethod;
                return run ? f.apply(DATE) : f;
            }

            public static Object argumentAfterReceiver(boolean run) {
                BiFunction<LambdaValueTypeTest, DateTime, String> f = LambdaValueTypeTest::dayOfInstanceMethod;
                return run ? f.apply(new LambdaValueTypeTest(DATE), DATE) : f;
            }

            public static Object constructor(boolean run) {
                Function<DateTime, LambdaValueTypeTest> f = LambdaValueTypeTest::new;
                return run ? f.apply(DATE) : f;
            }

            interface Mixed<A, B, C, D> { String apply(A a, B b, C c, D d); }

            public static Object severalArguments(boolean run) {
                Mixed<Integer, DateTime, Integer, Decimal> f = LambdaValueTypeTest::mixed;
                return run ? f.apply(1, DATE, 2, new Decimal(3)) : f;
            }

            public static Object enumArgument(boolean run) {
                Function<DayOfWeek, Integer> f = day -> day.Value;
                return run ? f.apply(DayOfWeek.wrap(DayOfWeek.Tuesday)) : f;
            }

            public static Object valueArgument(boolean run) {
                DateToText f = LambdaValueTypeTest::day;
                return run ? f.apply(DATE) : f;
            }

            public static Object nullArgument(boolean run) {
                Function<DateTime, String> f = LambdaValueTypeTest::day;
                return run ? f.apply(null) : f;
            }

            public static Object wrongArgument(boolean run) {
                Function<DateTime, String> f = LambdaValueTypeTest::day;
                if (!run)
                    return f;

                try {
                    return f.apply(LambdaValueTypeTest.<DateTime>cast("text"));
                } catch (ClassCastException e) {
                    return "ClassCastException";
                }
            }

            // arguments of a method that takes the object

            public static Object argumentAsObject(boolean run) {
                Function<DateTime, String> f = LambdaValueTypeTest::dayOfObject;
                return run ? f.apply(DATE) : f;
            }

            public static Object nullArgumentAsObject(boolean run) {
                Function<DateTime, String> f = LambdaValueTypeTest::dayOfObject;
                return run ? f.apply(null) : f;
            }

            public static Object argumentAsValueType(boolean run) {
                Function<DateTime, String> f = LambdaValueTypeTest::dayOfValueType;
                return run ? f.apply(DATE) : f;
            }

            public static Object argumentAsInterface(boolean run) {
                Function<DateTime, String> f = LambdaValueTypeTest::dayOfInterface;
                return run ? f.apply(DATE) : f;
            }

            public static Object valueArgumentAsObject(boolean run) {
                DateToText f = LambdaValueTypeTest::dayOfObject;
                return run ? f.apply(DATE) : f;
            }

            public static Object valueArgumentAsInterface(boolean run) {
                DateToText f = LambdaValueTypeTest::dayOfInterface;
                return run ? f.apply(DATE) : f;
            }

            // results

            public static Object lambdaResult(boolean run) {
                Supplier<DateTime> f = () -> new DateTime(2026, 12, 29);
                return run ? f.get().get_Day() : f;
            }

            public static Object staticMethodResult(boolean run) {
                Supplier<DateTime> f = LambdaValueTypeTest::date;
                return run ? f.get().get_Day() : f;
            }

            public static Object enumResult(boolean run) {
                Function<DateTime, DayOfWeek> f = date -> date.get_DayOfWeek();
                return run ? f.apply(DATE).Value : f;
            }

            public static Object largeResult(boolean run) {
                UnaryOperator<Decimal> f = Decimal::Negate;
                return run ? Decimal.ToInt32(f.apply(new Decimal(3))) : f;
            }

            public static Object resultAsObject(boolean run) {
                Supplier<Object> f = LambdaValueTypeTest::date;
                return run ? dayOfObject(f.get()) : f;
            }

            public static Object resultAsInterface(boolean run) {
                Supplier<IComparable> f = LambdaValueTypeTest::date;
                return run ? dayOfInterface(f.get()) : f;
            }

            public static Object unusedResult(boolean run) {
                Runnable f = LambdaValueTypeTest::date;
                if (run)
                    f.run();

                return run ? "done" : f;
            }

            public static Object valueResult(boolean run) {
                DateSource f = LambdaValueTypeTest::date;
                return run ? f.get().get_Day() : f;
            }

            public static Object valueResultOfGenericMethod(boolean run) {
                DateToDate f = LambdaValueTypeTest::same;
                return run ? f.apply(DATE).get_Day() : f;
            }

            public static Object wrongValueResult(boolean run) {
                ObjectToDate f = LambdaValueTypeTest::cast;
                if (!run)
                    return f;

                try {
                    return f.apply("text");
                } catch (ClassCastException e) {
                    return "ClassCastException";
                }
            }

            public static Object bridgeOfInterface(boolean run) {
                DateStep f = date -> date.AddDays(1);
                Step<DateTime> g = f;
                return run ? f.apply(DATE).get_Day() + " " + g.apply(DATE).get_Day() : f;
            }

            public static Object bothMethods(boolean run) {
                DateBoth f = date -> date.AddDays(1);
                Step<DateTime> g = f;
                DateToDate h = f;
                return run ? g.apply(DATE).get_Day() + " " + h.apply(DATE).get_Day() : f;
            }

            // constructors and factory methods of the value type

            public static Object newValue(boolean run) {
                Function<Long, DateTime> f = DateTime::new;
                return run ? f.apply(DATE.get_Ticks()).get_Day() : f;
            }

            public static Object newValueResult(boolean run) {
                TicksToDate f = DateTime::new;
                return run ? f.apply(DATE.get_Ticks()).get_Day() : f;
            }

            public static Object newDefaultValue(boolean run) {
                Supplier<DateTime> f = DateTime::new;
                return run ? f.get().get_Day() : f;
            }

            public static Object newDefaultValueResult(boolean run) {
                DateSource f = DateTime::new;
                return run ? f.get().get_Day() : f;
            }

            public static Object wrappedEnum(boolean run) {
                IntFunction<DayOfWeek> f = DayOfWeek::wrap;
                return run ? f.apply(DayOfWeek.Tuesday).Value : f;
            }

            // methods of the value type

            public static Object methodOfArgument(boolean run) {
                BiFunction<DateTime, Double, DateTime> f = DateTime::AddDays;
                return run ? f.apply(DATE, 1.0).get_Day() : f;
            }

            public static Object methodOfValueArgument(boolean run) {
                DateToInt f = DateTime::get_Day;
                return run ? f.apply(DATE) : f;
            }

            public static Object methodOfNull(boolean run) {
                Function<DateTime, Integer> f = DateTime::get_Day;
                if (!run)
                    return f;

                try {
                    return f.apply(null);
                } catch (NullPointerException e) {
                    return "NullPointerException";
                }
            }

            public static Object methodOfCapturedValue(boolean run) {
                DateTime date = DATE;
                Function<Double, DateTime> f = date::AddDays;
                return run ? f.apply(1.0).get_Day() : f;
            }

            public static Object inheritedMethodOfArgument(boolean run) {
                ToIntFunction<DateTime> f = DateTime::hashCode;
                return run ? f.applyAsInt(DATE) == DATE.hashCode() : f;
            }

            public static Object inheritedMethodOfValueArgument(boolean run) {
                DateToInt f = DateTime::hashCode;
                return run ? f.apply(DATE) == DATE.hashCode() : f;
            }

            public static Object inheritedMethodOfCapturedValue(boolean run) {
                DateTime date = DATE;
                Supplier<Integer> f = date::hashCode;
                return run ? f.get() == DATE.hashCode() : f;
            }

            public static Object inheritedMethodOfCapturedEnum(boolean run) {
                DayOfWeek day = DayOfWeek.wrap(DayOfWeek.Tuesday);
                Supplier<String> f = day::ToString;
                return run ? f.get() : f;
            }

            // captured values

            public static Object capturedValue(boolean run) {
                DateTime date = DATE;
                Supplier<Integer> f = () -> date.get_Day();
                return run ? f.get() : f;
            }

            public static Object serializedCapturedValue(boolean run) throws Exception {
                DateTime date = DATE;
                Supplier<Integer> f = (Supplier<Integer> & Serializable) () -> date.get_Day();
                if (!run)
                    return f;

                try {
                    new ObjectOutputStream(new ByteArrayOutputStream()).writeObject(f);
                    return "serialized";
                } catch (NotSerializableException e) {
                    return e.getMessage();
                }
            }

        }
        """;

    /// <summary>
    /// The parts of the .NET types that the tests use. Only the compiler sees them. The class loader finds the real types.
    /// </summary>
    static readonly InMemoryCodeUnit[] stubs =
    [
        new("cli.System.ValueType", """
            package cli.System;

            public abstract class ValueType { }
            """),
        new("cli.System.IComparable", """
            package cli.System;

            public interface IComparable { int CompareTo(java.lang.Object value); }
            """),
        new("cli.System.Enum", """
            package cli.System;

            public abstract class Enum extends ValueType { public native java.lang.String ToString(); }
            """),
        new("cli.System.DayOfWeek", """
            package cli.System;

            public final class DayOfWeek extends Enum {

                public static final int Tuesday = 2;

                public int Value;

                public static native DayOfWeek wrap(int value);

            }
            """),
        new("cli.System.DateTime", """
            package cli.System;

            public final class DateTime extends ValueType implements IComparable {

                public DateTime() { }

                public DateTime(long ticks) { }

                public DateTime(int year, int month, int day) { }

                public native DateTime AddDays(double value);

                public native int CompareTo(java.lang.Object value);

                public native int get_Day();

                public native DayOfWeek get_DayOfWeek();

                public native long get_Ticks();

            }
            """),
        new("cli.System.Decimal", """
            package cli.System;

            public final class Decimal extends ValueType {

                public Decimal(int value) { }

                public static native Decimal Negate(Decimal value);

                public static native int ToInt32(Decimal value);

            }
            """),
    ];

    /// <summary>
    /// The compiled class with the cases.
    /// </summary>
    static LambdaTestClass tests;

    /// <summary>
    /// Compiles the class with the cases.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        tests = new LambdaTestClass("LambdaValueTypeTest", Source, stubs);
    }

    /// <summary>
    /// A method that takes the value gets it out of the box. <c>null</c> becomes the default value, as in any other call.
    /// </summary>
    [TestMethod]
    [DataRow("lambda", "30")]
    [DataRow("staticMethod", "day 29")]
    [DataRow("instanceMethod", "day 29")]
    [DataRow("argumentAfterReceiver", "day 29")]
    [DataRow("constructor", "field 29")]
    [DataRow("severalArguments", "1 29 2.0 3")]
    [DataRow("enumArgument", "2")]
    [DataRow("valueArgument", "day 29")]
    [DataRow("nullArgument", "day 1")]
    [DataRow("wrongArgument", "ClassCastException")]
    public void PassesValue(string name, string expected)
    {
        tests.Run(name).Should().Be(expected);
    }

    /// <summary>
    /// A method that takes a supertype of the value type gets the object, and <c>null</c> stays <c>null</c>.
    /// </summary>
    [TestMethod]
    [DataRow("argumentAsObject", "object 29")]
    [DataRow("nullArgumentAsObject", "null")]
    [DataRow("argumentAsValueType", "value type 29")]
    [DataRow("argumentAsInterface", "interface 29")]
    [DataRow("valueArgumentAsObject", "object 29")]
    [DataRow("valueArgumentAsInterface", "interface 29")]
    public void PassesObject(string name, string expected)
    {
        tests.Run(name).Should().Be(expected);
    }

    /// <summary>
    /// The value that a method returns becomes an object, unless the interface method returns the value as well.
    /// </summary>
    [TestMethod]
    [DataRow("lambdaResult", "29")]
    [DataRow("staticMethodResult", "29")]
    [DataRow("enumResult", "2")]
    [DataRow("largeResult", "-3")]
    [DataRow("resultAsObject", "object 29")]
    [DataRow("resultAsInterface", "interface 29")]
    [DataRow("unusedResult", "done")]
    [DataRow("valueResult", "29")]
    [DataRow("valueResultOfGenericMethod", "29")]
    [DataRow("wrongValueResult", "ClassCastException")]
    [DataRow("bridgeOfInterface", "30 30")]
    [DataRow("bothMethods", "30 30")]
    public void ReturnsValue(string name, string expected)
    {
        tests.Run(name).Should().Be(expected);
    }

    /// <summary>
    /// A constructor reference returns the new value, as an object or as the value itself.
    /// </summary>
    [TestMethod]
    [DataRow("newValue", "29")]
    [DataRow("newValueResult", "29")]
    [DataRow("newDefaultValue", "1")]
    [DataRow("newDefaultValueResult", "1")]
    [DataRow("wrappedEnum", "2")]
    public void CreatesValue(string name, string expected)
    {
        tests.Run(name).Should().Be(expected);
    }

    /// <summary>
    /// A method of the value type takes the address of the value, and one that it inherits takes the object.
    /// </summary>
    [TestMethod]
    [DataRow("methodOfArgument", "30")]
    [DataRow("methodOfValueArgument", "29")]
    [DataRow("methodOfNull", "NullPointerException")]
    [DataRow("methodOfCapturedValue", "30")]
    [DataRow("inheritedMethodOfArgument", "true")]
    [DataRow("inheritedMethodOfValueArgument", "true")]
    [DataRow("inheritedMethodOfCapturedValue", "true")]
    [DataRow("inheritedMethodOfCapturedEnum", "Tuesday")]
    public void CallsMethodOfValue(string name, string expected)
    {
        tests.Run(name).Should().Be(expected);
    }

    /// <summary>
    /// A lambda keeps the values that it uses. A serializable one hands them to the serialization as objects, which refuses
    /// .NET types with the exception that Java has for that.
    /// </summary>
    [TestMethod]
    [DataRow("capturedValue", "29")]
    [DataRow("serializedCapturedValue", "cli.System.DateTime")]
    public void CapturesValue(string name, string expected)
    {
        tests.Run(name).Should().Be(expected);
    }

}
