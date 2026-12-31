package ikvm.tests.java.java.lang;

import java.util.Arrays;
import java.util.Random;
import java.util.function.DoubleBinaryOperator;
import java.util.function.DoubleUnaryOperator;

/**
 * The results of StrictMath have to be those of fdlibm, bit for bit. The expected ones come from HotSpot 8.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class StrictMathTests {

    static void check(String function, double argument, double expected, double actual) {
        if (Double.compare(expected, actual) != 0)
            throw new AssertionError(function + "(" + argument + ") should be " + expected + ", but is " + actual);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void logShouldBeExact() {
        check("log", 0.09, -2.407945608651872, StrictMath.log(0.09));
        check("log", 1.4, 0.33647223662121284, StrictMath.log(1.4));
        check("log", 3, 1.0986122886681096, StrictMath.log(3));
        check("log", 687.5, 6.533061829540726, StrictMath.log(687.5));
        check("log", 0, Double.NEGATIVE_INFINITY, StrictMath.log(0));
        check("log", -1, Double.NaN, StrictMath.log(-1));
        check("log", Double.POSITIVE_INFINITY, Double.POSITIVE_INFINITY, StrictMath.log(Double.POSITIVE_INFINITY));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void log10ShouldBeExact() {
        check("log10", 0.6, -0.22184874961635637, StrictMath.log10(0.6));
        check("log10", 11, 1.041392685158225, StrictMath.log10(11));
        check("log10", 700.5, 2.845408139621793, StrictMath.log10(700.5));
        check("log10", 0, Double.NEGATIVE_INFINITY, StrictMath.log10(0));
        check("log10", -1, Double.NaN, StrictMath.log10(-1));
        for (int i = 0; i <= 22; i++)
            check("log10", Double.parseDouble("1e" + i), i, StrictMath.log10(Double.parseDouble("1e" + i)));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void hyperbolicFunctionsShouldBeExact() {
        check("sinh", 0.12, 0.12028820743110909, StrictMath.sinh(0.12));
        check("sinh", 2, 3.626860407847019, StrictMath.sinh(2));
        check("sinh", 711, Double.POSITIVE_INFINITY, StrictMath.sinh(711));
        check("sinh", -0.0, -0.0, StrictMath.sinh(-0.0));
        check("cosh", 0.27, 1.0366719725350504, StrictMath.cosh(0.27));
        check("cosh", 1, 1.543080634815244, StrictMath.cosh(1));
        check("cosh", -711, Double.POSITIVE_INFINITY, StrictMath.cosh(-711));
        check("tanh", 0.02, 0.01999733375993093, StrictMath.tanh(0.02));
        check("tanh", 0.51, 0.46994519893303754, StrictMath.tanh(0.51));
        check("tanh", 22, 1, StrictMath.tanh(22));
        check("tanh", -0.0, -0.0, StrictMath.tanh(-0.0));
    }

    /**
     * The smallest results have fewer digits, and need another calculation.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void expShouldBeExactForSmallestResults() {
        check("exp", -708, 3.307553003638408E-308, StrictMath.exp(-708));
        check("exp", -709, 1.216780750623423E-308, StrictMath.exp(-709));
        check("exp", -720, 2.0322308024295E-313, StrictMath.exp(-720));
        check("exp", -745, 4.9E-324, StrictMath.exp(-745));
        check("exp", -746, 0, StrictMath.exp(-746));
        check("Math.exp", -720, 2.0322308024295E-313, Math.exp(-720));
    }

    /**
     * Random gets its Gaussian numbers with the logarithm of StrictMath, so that they are the same everywhere.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void nextGaussianShouldBeTheSameEverywhere() {
        Random random = new Random(7);
        long hash = 0;
        for (int i = 0; i < 1000; i++)
            hash = 31 * hash + Double.doubleToLongBits(random.nextGaussian());
        checkHash("nextGaussian", 0xef0ebbdd9d322799L, hash);
    }

    static void checkHash(String function, long expected, long actual) {
        if (expected != actual)
            throw new AssertionError("some results of " + function + " are different: " + Long.toHexString(actual) + " instead of " + Long.toHexString(expected));
    }

    static long hash(double[] arguments, DoubleUnaryOperator function) {
        long hash = 0;
        for (double argument : arguments)
            hash = 31 * hash + Double.doubleToLongBits(function.applyAsDouble(argument));
        return hash;
    }

    static long hash(double[] arguments, DoubleBinaryOperator function) {
        long hash = 0;
        for (int i = 0; i < arguments.length; i++)
            hash = 31 * hash + Double.doubleToLongBits(function.applyAsDouble(arguments[i], arguments[(i + 1) % arguments.length]));
        return hash;
    }

    /**
     * All functions with 10,000 arguments: small and large ones, such that lie beyond the limits of a function, and any
     * others that a double can have.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void allFunctionsShouldGiveTheResultsOfFdlibm() {
        double[] special = {
            0.0, -0.0, 1, -1, Double.NaN, Double.POSITIVE_INFINITY, Double.NEGATIVE_INFINITY, Double.MIN_VALUE,
            Double.MIN_NORMAL, Double.MAX_VALUE, -Double.MAX_VALUE, 0.5, 2, 10, 22, 710.475, 711, -745.5
        };
        double[] x = Arrays.copyOf(special, 10000);
        Random random = new Random(42);
        for (int i = special.length; i < x.length; i++)
            x[i] = i % 4 == 0 ? random.nextDouble()
                : i % 4 == 1 ? 50 * (random.nextDouble() - 0.5)
                : i % 4 == 2 ? 1500 * (random.nextDouble() - 0.5)
                : Double.longBitsToDouble(random.nextLong());

        checkHash("sin", 0x52ec819eeb8a0157L, hash(x, StrictMath::sin));
        checkHash("cos", 0xbf53792888943dedL, hash(x, StrictMath::cos));
        checkHash("tan", 0x25a4f03c083b3b52L, hash(x, StrictMath::tan));
        checkHash("asin", 0xc7b810d8213f549eL, hash(x, StrictMath::asin));
        checkHash("acos", 0x9dd24ddcea2d2743L, hash(x, StrictMath::acos));
        checkHash("atan", 0xad5b51cb16bc443fL, hash(x, StrictMath::atan));
        checkHash("exp", 0x199d432a68de5d49L, hash(x, StrictMath::exp));
        checkHash("log", 0x9b64108bde0d9544L, hash(x, StrictMath::log));
        checkHash("log10", 0x929266310338e4eeL, hash(x, StrictMath::log10));
        checkHash("sqrt", 0x83c1930c8bc35e40L, hash(x, StrictMath::sqrt));
        checkHash("cbrt", 0x3aaf278df2a205L, hash(x, StrictMath::cbrt));
        checkHash("sinh", 0x54949b7e3e1d4e6aL, hash(x, StrictMath::sinh));
        checkHash("cosh", 0x135527575182a16cL, hash(x, StrictMath::cosh));
        checkHash("tanh", 0x88526ce4d9f5debdL, hash(x, StrictMath::tanh));
        checkHash("expm1", 0xa8a335b009c790d6L, hash(x, StrictMath::expm1));
        checkHash("log1p", 0x3838085697ab44abL, hash(x, StrictMath::log1p));
        checkHash("atan2", 0x975d8c89ac85823eL, hash(x, StrictMath::atan2));
        checkHash("pow", 0xc61acb33312f0f93L, hash(x, StrictMath::pow));
        checkHash("IEEEremainder", 0x5b44bb97c6a944c8L, hash(x, StrictMath::IEEEremainder));
        checkHash("hypot", 0x7d6f372a8f2b29f0L, hash(x, StrictMath::hypot));
    }

    /**
     * Math doesn't have to give the results of StrictMath. HotSpot has more exact functions for these two, and so does .NET.
     */
    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void mathShouldUseTheLogarithmsOfDotNet() {
        for (int i = 1; i < 1000; i++) {
            check("Math.log", i / 10.0, cli.System.Math.Log(i / 10.0), Math.log(i / 10.0));
            check("Math.log10", i / 10.0, cli.System.Math.Log10(i / 10.0), Math.log10(i / 10.0));
        }
    }

}
