package ikvm.tests.java.java.lang;

/**
 * Line numbers in the stack traces of classes that ikvmc compiled. In a Release build their code is optimized.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class StackTraceTests {

    /**
     * Often enough for .NET to optimize the machine code, too.
     */
    static final int REPETITIONS = 1000;

    interface Code {

        int run(String[] numbers);

    }

    /**
     * Adds numbers in several places, each in a line of its own. What isn't a number throws there.
     */
    static int addInStatements(String[] numbers) {
        int sum = Integer.parseInt(numbers[0]);
        if (sum == 1)
            sum += Integer.parseInt(numbers[1]);
        for (int i = 0; i < 2; i++)
            sum += Integer.parseInt(numbers[2]);
        switch (sum) {
            case 4:
                sum += Integer.parseInt(numbers[3]);
        }
        return sum;
    }

    /**
     * Adds numbers like the method above. The line of the second try has no code of its own.
     */
    static int addInTryBlocks(String[] numbers) {
        int sum = 0;
        try {
            sum += Integer.parseInt(numbers[0]);
        } catch (IllegalStateException e) {
            sum--;
        } finally {
            try {
                sum += Integer.parseInt(numbers[1]);
            } finally {
                sum += Integer.parseInt(numbers[2]);
            }
        }
        sum += Integer.parseInt(numbers[3]);
        if (sum > 9)
            sum--;
        return sum;
    }

    /**
     * Lets the code throw in each place, again and again, and checks the distance of the lines from the one of the first place.
     */
    static void checkLines(String method, Code code, int... distances) {
        int first = 0;

        for (int i = 0; i < REPETITIONS; i++) {
            for (int place = 0; place < distances.length; place++) {
                String[] numbers = { "1", "1", "1", "1" };
                numbers[place] = "x";
                int line = getLine(catchException(code, numbers), method);

                // .NET may have inlined the method, but not at the first call
                if (line == 0 && i > 0)
                    continue;

                if (first == 0)
                    first = line;

                if (line != first + distances[place])
                    throw new AssertionError(method + ": the line of place " + place + " is wrong by " + (line - first - distances[place]) + " in repetition " + i);
            }
        }
    }

    static NumberFormatException catchException(Code code, String[] numbers) {
        try {
            code.run(numbers);
        } catch (NumberFormatException e) {
            return e;
        }

        throw new AssertionError("no exception");
    }

    static int getLine(Throwable e, String method) {
        for (StackTraceElement element : e.getStackTrace())
            if (element.getMethodName().equals(method))
                return element.getLineNumber();

        return 0;
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canGetLinesOfStatements() {
        checkLines("addInStatements", numbers -> addInStatements(numbers), 0, 2, 4, 7);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canGetLinesOfTryBlocks() {
        checkLines("addInTryBlocks", numbers -> addInTryBlocks(numbers), 0, 5, 7, 10);
    }

}
