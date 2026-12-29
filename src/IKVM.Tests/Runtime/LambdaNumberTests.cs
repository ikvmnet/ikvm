using System.Collections.Generic;
using System.Linq;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests for method references that widen a number. The method can take a wider primitive type than the interface method
/// gets, boxed or not, as in <c>Function&lt;Integer, Double&gt; f = Math::sqrt</c>, and it can return a narrower one than
/// the interface method returns. The expected results are those of HotSpot.
/// </summary>
[TestClass]
public class LambdaNumberTests
{

    /// <summary>
    /// Gets every widening conversion of the Java language (JLS 5.1.2): the class of the boxed number, its primitive type,
    /// the wider primitive type, a number as Java source and the converted number as Java writes it. The numbers are
    /// negative or too large for the wider type where that is possible.
    /// </summary>
    public static IEnumerable<object[]> Conversions =>
    [
        ["Byte", "byte", "short", "(byte) -1", "-1"],
        ["Byte", "byte", "int", "(byte) -1", "-1"],
        ["Byte", "byte", "long", "(byte) -1", "-1"],
        ["Byte", "byte", "float", "(byte) -1", "-1.0"],
        ["Byte", "byte", "double", "(byte) -1", "-1.0"],
        ["Short", "short", "int", "(short) -2", "-2"],
        ["Short", "short", "long", "(short) -2", "-2"],
        ["Short", "short", "float", "(short) -2", "-2.0"],
        ["Short", "short", "double", "(short) -2", "-2.0"],
        ["Character", "char", "int", "'\\uffff'", "65535"],
        ["Character", "char", "long", "'\\uffff'", "65535"],
        ["Character", "char", "float", "'\\uffff'", "65535.0"],
        ["Character", "char", "double", "'\\uffff'", "65535.0"],
        ["Integer", "int", "long", "-3", "-3"],
        ["Integer", "int", "float", "16777217", "1.6777216E7"],
        ["Integer", "int", "double", "16777217", "1.6777217E7"],
        ["Long", "long", "float", "9007199254740993L", "9.0071993E15"],
        ["Long", "long", "double", "9007199254740993L", "9.007199254740992E15"],
        ["Float", "float", "double", "0.1f", "0.10000000149011612"],
    ];

    /// <summary>
    /// The classes for the conversions, by their names.
    /// </summary>
    static Dictionary<string, LambdaTestClass> classes;

    /// <summary>
    /// Compiles a class for each conversion.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        classes = Conversions
            .Select(i => (Name: GetClassName((string)i[0], (string)i[2]), Source: GetSource((string)i[0], (string)i[1], (string)i[2], (string)i[3])))
            .ToDictionary(i => i.Name, i => new LambdaTestClass(i.Name, i.Source));
    }

    /// <summary>
    /// Gets the name of the class for a conversion.
    /// </summary>
    /// <param name="boxed"></param>
    /// <param name="wider"></param>
    /// <returns></returns>
    static string GetClassName(string boxed, string wider) => $"{boxed}To{wider}";

    /// <summary>
    /// Gets the source of the class for a conversion, with a case for each place where a method reference converts a number.
    /// </summary>
    /// <param name="boxed"></param>
    /// <param name="primitive"></param>
    /// <param name="wider"></param>
    /// <param name="number"></param>
    /// <returns></returns>
    static string GetSource(string boxed, string primitive, string wider, string number) => $$"""
        import java.util.function.BiFunction;
        import java.util.function.Function;

        public class {{GetClassName(boxed, wider)}} {

            interface FromPrimitive { String apply({{primitive}} number); }

            interface ToWider { {{wider}} apply({{primitive}} number); }

            static final {{boxed}} NUMBER = {{number}};

            final {{wider}} field;

            {{GetClassName(boxed, wider)}}({{wider}} number) { field = number; }

            public String toString() { return String.valueOf(field); }

            static String staticMethod({{wider}} number) { return String.valueOf(number); }

            String instanceMethod({{wider}} number) { return String.valueOf(number); }

            static {{boxed}} box({{primitive}} number) { return number; }

            static {{primitive}} same({{primitive}} number) { return number; }

            public static Object argumentOfStaticMethod(boolean run) {
                Function<{{boxed}}, String> f = {{GetClassName(boxed, wider)}}::staticMethod;
                return run ? f.apply(NUMBER) : f;
            }

            public static Object argumentOfInstanceMethod(boolean run) {
                Function<{{boxed}}, String> f = new {{GetClassName(boxed, wider)}}(({{wider}}) 0)::instanceMethod;
                return run ? f.apply(NUMBER) : f;
            }

            public static Object argumentAfterReceiver(boolean run) {
                BiFunction<{{GetClassName(boxed, wider)}}, {{boxed}}, String> f = {{GetClassName(boxed, wider)}}::instanceMethod;
                return run ? f.apply(new {{GetClassName(boxed, wider)}}(({{wider}}) 0), NUMBER) : f;
            }

            public static Object argumentOfConstructor(boolean run) {
                Function<{{boxed}}, {{GetClassName(boxed, wider)}}> f = {{GetClassName(boxed, wider)}}::new;
                return run ? f.apply(NUMBER) : f;
            }

            public static Object nullArgument(boolean run) {
                Function<{{boxed}}, String> f = {{GetClassName(boxed, wider)}}::staticMethod;
                if (!run)
                    return f;

                try {
                    return f.apply(null);
                } catch (NullPointerException e) {
                    return "NullPointerException";
                }
            }

            public static Object primitiveArgument(boolean run) {
                FromPrimitive f = {{GetClassName(boxed, wider)}}::staticMethod;
                return run ? f.apply(NUMBER) : f;
            }

            public static Object boxedResult(boolean run) {
                ToWider f = {{GetClassName(boxed, wider)}}::box;
                return run ? f.apply(NUMBER) : f;
            }

            public static Object boxedResultOfConstructor(boolean run) {
                ToWider f = {{boxed}}::new;
                return run ? f.apply(NUMBER) : f;
            }

            public static Object primitiveResult(boolean run) {
                ToWider f = {{GetClassName(boxed, wider)}}::same;
                return run ? f.apply(NUMBER) : f;
            }

        }
        """;

    /// <summary>
    /// Runs the given case of the class for a conversion.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="boxed"></param>
    /// <param name="wider"></param>
    /// <returns></returns>
    static string Run(string name, string boxed, string wider) => classes[GetClassName(boxed, wider)].Run(name);

    /// <summary>
    /// A static method gets the boxed number as a wider primitive type.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Conversions))]
    public void WidensBoxedArgumentOfStaticMethod(string boxed, string primitive, string wider, string number, string expected)
    {
        Run("argumentOfStaticMethod", boxed, wider).Should().Be(expected);
    }

    /// <summary>
    /// An instance method of an object that the method reference holds gets the boxed number as a wider primitive type.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Conversions))]
    public void WidensBoxedArgumentOfInstanceMethod(string boxed, string primitive, string wider, string number, string expected)
    {
        Run("argumentOfInstanceMethod", boxed, wider).Should().Be(expected);
    }

    /// <summary>
    /// An instance method of the first argument gets the second one, a boxed number, as a wider primitive type.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Conversions))]
    public void WidensBoxedArgumentAfterReceiver(string boxed, string primitive, string wider, string number, string expected)
    {
        Run("argumentAfterReceiver", boxed, wider).Should().Be(expected);
    }

    /// <summary>
    /// A constructor gets the boxed number as a wider primitive type.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Conversions))]
    public void WidensBoxedArgumentOfConstructor(string boxed, string primitive, string wider, string number, string expected)
    {
        Run("argumentOfConstructor", boxed, wider).Should().Be(expected);
    }

    /// <summary>
    /// There is no number to unbox.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Conversions))]
    public void NullArgumentThrowsNullPointerException(string boxed, string primitive, string wider, string number, string expected)
    {
        Run("nullArgument", boxed, wider).Should().Be("NullPointerException");
    }

    /// <summary>
    /// A method gets a number that isn't boxed as a wider primitive type.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Conversions))]
    public void WidensPrimitiveArgument(string boxed, string primitive, string wider, string number, string expected)
    {
        Run("primitiveArgument", boxed, wider).Should().Be(expected);
    }

    /// <summary>
    /// The interface method returns the boxed number of a method as a wider primitive type.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Conversions))]
    public void WidensBoxedResult(string boxed, string primitive, string wider, string number, string expected)
    {
        Run("boxedResult", boxed, wider).Should().Be(expected);
    }

    /// <summary>
    /// The interface method returns the number that a constructor of its class creates as a wider primitive type.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Conversions))]
    public void WidensBoxedResultOfConstructor(string boxed, string primitive, string wider, string number, string expected)
    {
        Run("boxedResultOfConstructor", boxed, wider).Should().Be(expected);
    }

    /// <summary>
    /// The interface method returns a number that isn't boxed as a wider primitive type.
    /// </summary>
    [TestMethod]
    [DynamicData(nameof(Conversions))]
    public void WidensPrimitiveResult(string boxed, string primitive, string wider, string number, string expected)
    {
        Run("primitiveResult", boxed, wider).Should().Be(expected);
    }

}
