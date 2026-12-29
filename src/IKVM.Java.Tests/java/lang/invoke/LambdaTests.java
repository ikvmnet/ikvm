package ikvm.tests.java.java.lang.invoke;

import java.util.function.BiFunction;
import java.util.function.Function;
import java.util.function.ToIntFunction;

import cli.System.DateTime;

/**
 * Calls lambdas and method references for which ikvmc has generated the classes. It shares the code for that with the
 * runtime, whose tests cover every conversion of an argument or a result.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class LambdaTests {

    static final DateTime DATE = new DateTime(2026, 12, 29);

    interface TextSource {

        CharSequence get();

    }

    static String text() {
        return "text";
    }

    static int dayOfObject(Object date) {
        return ((DateTime) date).get_Day();
    }

    static void checkEquals(Object expected, Object actual) {
        if (!expected.equals(actual))
            throw new AssertionError("expected " + expected + ", but got " + actual);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canWidenBoxedArgument() throws Throwable {
        Function<Integer, Double> f = Math::sqrt;
        checkEquals(3.0, f.apply(9));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canWidenBoxedResult() throws Throwable {
        ToIntFunction<String> f = Byte::valueOf;
        checkEquals(-1, f.applyAsInt("-1"));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canPassAndReturnValueType() throws Throwable {
        Function<DateTime, DateTime> f = date -> date.AddDays(1);
        checkEquals(30, f.apply(DATE).get_Day());
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canPassValueTypeAsObject() throws Throwable {
        Function<DateTime, Integer> f = LambdaTests::dayOfObject;
        checkEquals(29, f.apply(DATE));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCreateValueType() throws Throwable {
        Function<Long, DateTime> f = DateTime::new;
        checkEquals(29, f.apply(DATE.get_Ticks()).get_Day());
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCallMethodOfValueType() throws Throwable {
        BiFunction<DateTime, Double, DateTime> f = DateTime::AddDays;
        checkEquals(30, f.apply(DATE, 1.0).get_Day());
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canReturnStringAsCharSequence() throws Throwable {
        TextSource f = LambdaTests::text;
        checkEquals("text", f.get().toString());
    }

}
