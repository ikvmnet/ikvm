package ikvm.tests.java.sun.reflect.annotation;

import java.lang.annotation.Annotation;
import java.lang.annotation.Repeatable;
import java.lang.annotation.Retention;
import java.lang.annotation.RetentionPolicy;
import java.util.function.Function;

/**
 * Annotation types for AnnotationAttributeTests, and classes that use them. The annotations of First and Same have equal
 * values, those of Other have different ones.
 */
public class AnnotationAttributeTestClasses {

    @Retention(RetentionPolicy.RUNTIME)
    public @interface Plain {

        String value() default "default";

    }

    // javac adds a method for the lambda that isn't a member

    @Retention(RetentionPolicy.RUNTIME)
    public @interface WithLambda {

        Function<String, String> CONSTANT = s -> s + "!";

        String value() default "default";

    }

    @Retention(RetentionPolicy.RUNTIME)
    @interface NotPublic {

        String value() default "default";

    }

    // the annotation type is public, but the type of its member isn't

    enum Color {

        RED,
        GREEN

    }

    @Retention(RetentionPolicy.RUNTIME)
    public @interface WithHiddenType {

        Color value() default Color.RED;

    }

    // when an annotation is repeated, the attribute is the one of the container, and its value is an array of annotations

    @Repeatable(Entries.class)
    @Retention(RetentionPolicy.RUNTIME)
    public @interface Entry {

        Function<String, String> CONSTANT = s -> s + "!";

        String value();

    }

    @Retention(RetentionPolicy.RUNTIME)
    public @interface Entries {

        Entry[] value();

    }

    @Plain
    @WithLambda
    @NotPublic
    @WithHiddenType
    @Entry("1")
    @Entry("2")
    public static class First {

    }

    @Plain("default")
    @WithLambda("default")
    @NotPublic("default")
    @WithHiddenType(Color.RED)
    @Entry("1")
    @Entry("2")
    public static class Same {

    }

    @Plain("other")
    @WithLambda("other")
    @NotPublic("other")
    @WithHiddenType(Color.GREEN)
    @Entry("1")
    @Entry("other")
    public static class Other {

    }

    @Entry("1")
    @Entry("2")
    @Entry("3")
    public static class MoreEntries {

    }

    // a class can implement an annotation type like any other interface

    public static class NotPublicImplementation implements NotPublic {

        private final String value;

        public NotPublicImplementation(String value) {
            this.value = value;
        }

        @Override
        public String value() {
            return value;
        }

        @Override
        public Class<? extends Annotation> annotationType() {
            return NotPublic.class;
        }

    }

}
