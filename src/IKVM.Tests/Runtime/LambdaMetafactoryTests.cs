using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    /// <summary>
    /// Tests for the classes the runtime defines to implement the functional interface of a LambdaMetafactory call site.
    /// </summary>
    [TestClass]
    public class LambdaMetafactoryTests
    {

        const string ClassName = "LambdaMetafactoryTest";

        const string Source = """
            import java.io.Serializable;
            import java.util.ArrayList;
            import java.util.Arrays;
            import java.util.function.BiFunction;
            import java.util.function.Function;
            import java.util.function.IntFunction;
            import java.util.function.IntSupplier;
            import java.util.function.IntUnaryOperator;
            import java.util.function.Predicate;
            import java.util.function.Supplier;
            import java.util.function.ToIntFunction;
            import java.util.stream.IntStream;

            public class LambdaMetafactoryTest {

                interface Measure {
                    int apply(CharSequence cs);
                }

                interface Text extends CharSequence {
                }

                interface Bounded<T extends CharSequence> {
                    int apply(T t);
                }

                interface TextToText {
                    CharSequence apply(CharSequence cs);
                }

                interface TextToObject {
                    Object apply(CharSequence cs);
                }

                interface TextSource {
                    CharSequence get();
                }

                interface SerializableSource {
                    Serializable get();
                }

                // a lambda has to implement two methods for this one, because it inherits them from different interfaces

                interface Step<T> {
                    T apply(T t);
                }

                interface BothTexts extends Step<CharSequence>, TextToText {
                }

                static final class Chars implements Text {

                    final String s;

                    Chars(String s) { this.s = s; }

                    public int length() { return s.length(); }

                    public char charAt(int index) { return s.charAt(index); }

                    public CharSequence subSequence(int start, int end) { return s.subSequence(start, end); }

                    public String toString() { return s; }

                }

                static String abc() { return "abc"; }

                static CharSequence text() { return "abc"; }

                static int length(CharSequence cs) { return cs.length(); }

                static <T> T same(T t) { return t; }

                static <T extends Serializable> T sameSerializable(T t) { return t; }

                @SuppressWarnings("unchecked")
                static <T> T number() { return (T) (Object) 42; }

                // each case returns its method reference when run is false, so that the test can check the class that
                // implements it before calling it, and the result of calling it when run is true

                public static Object unboundGhostMethod(boolean run) {
                    Function<CharSequence, Integer> f = CharSequence::length;
                    return run ? f.apply("abc") : f;
                }

                public static Object unboundGhostMethodOfGhostParameter(boolean run) {
                    Measure f = CharSequence::length;
                    return run ? f.apply(new StringBuilder("abcd")) : f;
                }

                public static Object unboundGhostDefaultMethod(boolean run) {
                    Function<CharSequence, IntStream> f = CharSequence::chars;
                    return run ? f.apply("ab").sum() : f;
                }

                public static Object unboundGhostMethodWithArgument(boolean run) {
                    BiFunction<CharSequence, Integer, Character> f = CharSequence::charAt;
                    return run ? f.apply("xyz", 1) : f;
                }

                public static Object unboundGhostMethodOfClass(boolean run) {
                    Function<String, Integer> f = CharSequence::length;
                    return run ? f.apply("hello") : f;
                }

                public static Object unboundGhostMethodOfSubinterface(boolean run) {
                    // javac 8 refers to the method as CharSequence.length, where it is declared
                    Function<Text, Integer> f = Text::length;
                    return run ? f.apply(new Chars("hi")) : f;
                }

                @SuppressWarnings({ "rawtypes", "unchecked" })
                public static Object unboundGhostMethodOfWrongObject(boolean run) {
                    Function f = (Function<CharSequence, Integer>) CharSequence::length;
                    if (!run)
                        return f;

                    try {
                        return f.apply(42);
                    } catch (ClassCastException e) {
                        return "ClassCastException";
                    }
                }

                public static Object unboundObjectMethod(boolean run) {
                    ToIntFunction<CharSequence> f = CharSequence::hashCode;
                    return run ? f.applyAsInt("x") : f;
                }

                public static Object boundGhostMethod(boolean run) {
                    CharSequence cs = new StringBuilder("four");
                    IntSupplier f = cs::length;
                    return run ? f.getAsInt() : f;
                }

                public static Object boundGhostMethodOfSubinterface(boolean run) {
                    Text t = new Chars("abc");
                    IntSupplier f = t::length;
                    return run ? f.getAsInt() : f;
                }

                public static Object boundObjectMethod(boolean run) {
                    CharSequence cs = "x";
                    IntSupplier f = cs::hashCode;
                    return run ? f.getAsInt() : f;
                }

                public static Object boundObjectMethodWithArgument(boolean run) {
                    CharSequence cs = "x";
                    Predicate<Object> f = cs::equals;
                    return run ? f.test("x") : f;
                }

                public static Object boundObjectMethodOfSerializable(boolean run) {
                    Serializable s = 42;
                    Supplier<String> f = s::toString;
                    return run ? f.get() : f;
                }

                public static Object boundObjectMethodOfCloneable(boolean run) {
                    Cloneable c = new ArrayList<>(Arrays.asList(3, 4));
                    Supplier<String> f = c::toString;
                    return run ? f.get() : f;
                }

                // arguments and results

                public static Object classToGhost(boolean run) {
                    Function<String, Integer> f = LambdaMetafactoryTest::length;
                    return run ? f.apply("abc") : f;
                }

                public static Object ghostToObject(boolean run) {
                    Function<CharSequence, Object> f = LambdaMetafactoryTest::same;
                    return run ? f.apply("abc") : f;
                }

                public static Object ghostArgumentToObject(boolean run) {
                    TextToObject f = LambdaMetafactoryTest::same;
                    return run ? f.apply("abc") : f;
                }

                public static Object ghostArgumentToClass(boolean run) {
                    Bounded<String> f = String::length;
                    return run ? f.apply("abc") : f;
                }

                @SuppressWarnings({ "rawtypes", "unchecked" })
                public static Object wrongGhostArgumentToClass(boolean run) {
                    Bounded f = (Bounded<String>) String::length;
                    if (!run)
                        return f;

                    try {
                        return f.apply(new StringBuilder("abc"));
                    } catch (ClassCastException e) {
                        return "ClassCastException";
                    }
                }

                @SuppressWarnings({ "rawtypes", "unchecked" })
                public static Object wrongArgumentAsGhost(boolean run) {
                    Function f = (Function<CharSequence, String>) String::valueOf;
                    if (!run)
                        return f;

                    try {
                        return f.apply(42);
                    } catch (ClassCastException e) {
                        return "ClassCastException";
                    }
                }

                public static Object primitiveToGhost(boolean run) {
                    IntFunction<Object> f = LambdaMetafactoryTest::sameSerializable;
                    return run ? f.apply(7) : f;
                }

                public static Object classAsGhost(boolean run) {
                    TextSource f = LambdaMetafactoryTest::abc;
                    return run ? f.get() : f;
                }

                public static Object ghostAsObject(boolean run) {
                    Supplier<Object> f = LambdaMetafactoryTest::text;
                    return run ? f.get() : f;
                }

                public static Object objectAsGhost(boolean run) {
                    TextToText f = LambdaMetafactoryTest::same;
                    return run ? f.apply("abc") : f;
                }

                public static Object wrongObjectAsGhost(boolean run) {
                    TextSource f = LambdaMetafactoryTest::number;
                    if (!run)
                        return f;

                    try {
                        return f.get();
                    } catch (ClassCastException e) {
                        return "ClassCastException";
                    }
                }

                // nothing checks the object here, because the interface method returns Object

                public static Object wrongObjectAsObject(boolean run) {
                    Supplier<String> f = LambdaMetafactoryTest::number;
                    return run ? ((Supplier<?>) f).get() : f;
                }

                public static Object primitiveAsGhost(boolean run) {
                    SerializableSource f = "abc"::length;
                    return run ? f.get() : f;
                }

                public static Object bothMethods(boolean run) {
                    BothTexts f = cs -> cs.subSequence(1, 3);
                    Step<CharSequence> g = f;
                    TextToText h = f;
                    return run ? g.apply("abc") + " " + h.apply("abc") : f;
                }

                public static Object primitiveThroughGhost(boolean run) {
                    IntUnaryOperator f = LambdaMetafactoryTest::sameSerializable;
                    return run ? f.applyAsInt(7) : f;
                }

            }
            """;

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
            tests = new LambdaTestClass(ClassName, Source);
        }

        [TestMethod]
        [DataRow("unboundGhostMethod", "3")]
        [DataRow("unboundGhostMethodOfGhostParameter", "4")]
        [DataRow("unboundGhostDefaultMethod", "195")]
        [DataRow("unboundGhostMethodWithArgument", "y")]
        [DataRow("unboundGhostMethodOfClass", "5")]
        [DataRow("unboundGhostMethodOfSubinterface", "2")]
        [DataRow("unboundGhostMethodOfWrongObject", "ClassCastException")]
        [DataRow("unboundObjectMethod", "120")]
        [DataRow("boundGhostMethod", "4")]
        [DataRow("boundGhostMethodOfSubinterface", "3")]
        [DataRow("boundObjectMethod", "120")]
        [DataRow("boundObjectMethodWithArgument", "true")]
        [DataRow("boundObjectMethodOfSerializable", "42")]
        [DataRow("boundObjectMethodOfCloneable", "[3, 4]")]
        public void MethodReferenceWithGhostInterfaceReceiver(string name, string expected)
        {
            // the methods of a ghost interface take their wrapper value by reference, and the methods of
            // java.lang.Object the object itself
            tests.Run(name).Should().Be(expected);
        }

        /// <summary>
        /// A wrapper value of a ghost interface is unwrapped before a cast or a conversion to a primitive type, and an object
        /// is wrapped after it.
        /// </summary>
        [TestMethod]
        [DataRow("classToGhost", "3")]
        [DataRow("ghostToObject", "abc")]
        [DataRow("ghostArgumentToObject", "abc")]
        [DataRow("ghostArgumentToClass", "3")]
        [DataRow("wrongGhostArgumentToClass", "ClassCastException")]
        [DataRow("wrongArgumentAsGhost", "ClassCastException")]
        [DataRow("primitiveToGhost", "7")]
        [DataRow("classAsGhost", "abc")]
        [DataRow("ghostAsObject", "abc")]
        [DataRow("objectAsGhost", "abc")]
        [DataRow("wrongObjectAsGhost", "ClassCastException")]
        [DataRow("wrongObjectAsObject", "42")]
        [DataRow("primitiveAsGhost", "3")]
        [DataRow("primitiveThroughGhost", "7")]
        [DataRow("bothMethods", "bc bc")]
        public void MethodReferenceWithGhostInterfaceArgumentOrResult(string name, string expected)
        {
            tests.Run(name).Should().Be(expected);
        }

        /// <summary>
        /// A lambda can return an object of a class that the class loader of its interface doesn't find.
        /// </summary>
        /// <param name="interfaces">The two interfaces with a method to implement. Their order decides which of the methods is the bridge.</param>
        [TestMethod]
        [DataRow("ItemSource, Source<Item>")]
        [DataRow("Source<Item>, ItemSource")]
        public void LambdaReturnsClassUnknownToInterface(string interfaces)
        {
            var compiler = new InMemoryCompiler([
                new InMemoryCodeUnit("Source", "public interface Source<T> { T get(); }"),
                new InMemoryCodeUnit("ItemSource", "public interface ItemSource { Item get(); }"),
                new InMemoryCodeUnit("BothSources", $"public interface BothSources extends {interfaces} {{ }}"),
                new InMemoryCodeUnit("Item", @"public class Item { public String toString() { return ""item""; } }"),
                new InMemoryCodeUnit("Items", """
                    public class Items {

                        public static String get() {
                            BothSources f = () -> new Item();
                            return ((Source<?>) f).get() + " " + ((ItemSource) f).get();
                        }

                    }
                    """)]);
            compiler.Compile();

            var parent = new ByteArrayClassLoader();
            foreach (var name in new[] { "Source", "ItemSource", "BothSources" })
                parent.Define(name, compiler.GetClassBytes(name));

            var loader = new ByteArrayClassLoader(parent);
            loader.Define("Item", compiler.GetClassBytes("Item"));
            loader.Define("Items", compiler.GetClassBytes("Items")).getMethod("get").invoke(null).Should().Be("item item");
        }

    }

}
