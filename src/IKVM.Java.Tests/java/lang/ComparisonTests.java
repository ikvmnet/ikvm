package ikvm.tests.java.java.lang;

/**
 * Compares numbers. Every comparison has a branch of its own, which leads over a few instructions only.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ComparisonTests {

    static void check(String actual, String expected) {
        if (!actual.equals(expected))
            throw new AssertionError("expected " + expected + ", but got " + actual);
    }

    static String compare(int a, int b) {
        String s = "";
        if (a == b) s += "== ";
        if (a != b) s += "!= ";
        if (a < b) s += "< ";
        if (a <= b) s += "<= ";
        if (a > b) s += "> ";
        if (a >= b) s += ">= ";
        return s.trim();
    }

    static String compare(long a, long b) {
        String s = "";
        if (a == b) s += "== ";
        if (a != b) s += "!= ";
        if (a < b) s += "< ";
        if (a <= b) s += "<= ";
        if (a > b) s += "> ";
        if (a >= b) s += ">= ";
        return s.trim();
    }

    static String compare(float a, float b) {
        String s = "";
        if (a == b) s += "== ";
        if (a != b) s += "!= ";
        if (a < b) s += "< ";
        if (a <= b) s += "<= ";
        if (a > b) s += "> ";
        if (a >= b) s += ">= ";
        return s.trim();
    }

    static String compare(double a, double b) {
        String s = "";
        if (a == b) s += "== ";
        if (a != b) s += "!= ";
        if (a < b) s += "< ";
        if (a <= b) s += "<= ";
        if (a > b) s += "> ";
        if (a >= b) s += ">= ";
        return s.trim();
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCompareInts() {
        check(compare(1, 2), "!= < <=");
        check(compare(2, 2), "== <= >=");
        check(compare(3, 2), "!= > >=");
        check(compare(-1, 1), "!= < <=");
        check(compare(Integer.MAX_VALUE, Integer.MIN_VALUE), "!= > >=");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCompareLongs() {
        check(compare(1L << 32, 2L << 32), "!= < <=");
        check(compare(2L << 32, 2L << 32), "== <= >=");
        check(compare(3L << 32, 2L << 32), "!= > >=");
        check(compare(-1L, 1L), "!= < <=");
        check(compare(Long.MAX_VALUE, Long.MIN_VALUE), "!= > >=");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCompareFloats() {
        check(compare(1f, 2f), "!= < <=");
        check(compare(2f, 2f), "== <= >=");
        check(compare(3f, 2f), "!= > >=");
        check(compare(0f, -0f), "== <= >=");
        check(compare(Float.NaN, 1f), "!=");
        check(compare(1f, Float.NaN), "!=");
        check(compare(Float.NaN, Float.NaN), "!=");
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canCompareDoubles() {
        check(compare(1d, 2d), "!= < <=");
        check(compare(2d, 2d), "== <= >=");
        check(compare(3d, 2d), "!= > >=");
        check(compare(0d, -0d), "== <= >=");
        check(compare(Double.NaN, 1d), "!=");
        check(compare(1d, Double.NaN), "!=");
        check(compare(Double.NaN, Double.NaN), "!=");
    }

}
