package ikvm.tests.java.sun.reflect.annotation;

import java.lang.annotation.ElementType;
import java.lang.annotation.Retention;
import java.lang.annotation.RetentionPolicy;
import java.lang.annotation.Target;
import java.util.Map;

/**
 * Annotations for AnnotationParserTests, with every kind of value and on everything that can have annotations.
 */
public class AnnotationParserTestClasses {

    public enum Color {

        RED,

        // the class of this constant isn't the enum type
        GREEN {

        }

    }

    /**
     * Says what it is on.
     */
    @Retention(RetentionPolicy.RUNTIME)
    public @interface Text {

        String value();

    }

    @Retention(RetentionPolicy.RUNTIME)
    public @interface Values {

        boolean booleanValue() default true;

        byte byteValue() default Byte.MIN_VALUE;

        char charValue() default Character.MAX_VALUE;

        short shortValue() default Short.MIN_VALUE;

        int intValue() default Integer.MIN_VALUE;

        long longValue() default Long.MIN_VALUE;

        float floatValue() default Float.NaN;

        double doubleValue() default -0.0;

        String stringValue() default "";

        Class<?> classValue() default Map.Entry.class;

        Color enumValue() default Color.GREEN;

        Text annotationValue() default @Text("default");

        boolean[] booleanArray() default { true, false };

        byte[] byteArray() default { -1, 0, 1 };

        char[] charArray() default { 'a', 'b' };

        short[] shortArray() default { -1, 0, 1 };

        int[] intArray() default { -1, 0, 1 };

        long[] longArray() default { -1, 0, 1 };

        float[] floatArray() default { 0.0F, -0.0F, Float.NEGATIVE_INFINITY };

        double[] doubleArray() default { 0.0, -0.0, Double.POSITIVE_INFINITY };

        String[] stringArray() default { "a", "b" };

        Class<?>[] classArray() default { void.class, int.class, long[][].class, Map.Entry[].class, Color.class };

        Color[] enumArray() default { Color.RED, Color.GREEN };

        Text[] annotationArray() default { @Text("1"), @Text("2") };

    }

    @Values
    public static class DefaultValues {

    }

    @Values(
        booleanValue = false,
        byteValue = Byte.MAX_VALUE,
        charValue = Character.MIN_VALUE,
        shortValue = Short.MAX_VALUE,
        intValue = Integer.MAX_VALUE,
        longValue = Long.MAX_VALUE,
        floatValue = Float.MIN_VALUE,
        doubleValue = Double.MAX_VALUE,
        // the NUL character, a surrogate pair, and halves of one, which .NET doesn't store without help
        stringValue = "\0 \ud83d\ude00 \ud800 \udc00",
        classValue = Color[].class,
        enumValue = Color.RED,
        annotationValue = @Text("other"),
        booleanArray = { },
        byteArray = { },
        charArray = { },
        shortArray = { },
        intArray = { },
        longArray = { },
        floatArray = { },
        doubleArray = { },
        stringArray = { },
        classArray = { },
        enumArray = { },
        annotationArray = { })
    public static class OtherValues {

    }

    /**
     * Has annotations on all its members. The second parameter has none.
     */
    @Text("class")
    public static class Members {

        @Text("field")
        public int field;

        @Text("static field")
        public static final int CONSTANT = 1;

        public int withoutAnnotation;

        @Text("constructor")
        public Members(@Text("first") int first, int second, @Text("third") @Values(intValue = 3) String third) {

        }

        @Text("method")
        public void method(@Text("first") int first, int second, @Text("third") @Values(intValue = 3) String third) {

        }

        @Text("static method")
        public static void staticMethod(@Text("first") int first, int second, @Text("third") @Values(intValue = 3) String third) {

        }

        public void withoutAnnotation(int first, int second) {

        }

    }

    /**
     * An annotation on the use of a type. The runtime keeps these in the format of the class file.
     */
    @Retention(RetentionPolicy.RUNTIME)
    @Target(ElementType.TYPE_USE)
    public @interface TypeText {

        String value();

        long number() default 0;

    }

    /**
     * The method has so many values that their constants don't fit in front of those of the annotations on types.
     */
    @Text("class")
    public static class WithTypeAnnotations extends @TypeText(value = "superclass", number = 1) Object {

        @Text("field")
        public Map<@TypeText(value = "key", number = 2) String, @TypeText(value = "value", number = 3) Integer> field;

        @Text("method")
        @Values(intArray = {
            1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12, 13, 14, 15, 16, 17, 18, 19, 20,
            21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31, 32, 33, 34, 35, 36, 37, 38, 39, 40 })
        public Map<@TypeText(value = "key", number = 4) String, @TypeText(value = "value", number = 5) Integer> method() {
            return null;
        }

    }

}
