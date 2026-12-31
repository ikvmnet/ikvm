package ikvm.tests.java.sun.reflect.annotation;

import java.lang.annotation.Inherited;
import java.lang.annotation.Repeatable;
import java.lang.annotation.Retention;
import java.lang.annotation.RetentionPolicy;

/**
 * Annotation types for AnnotationTypeTests, and classes that use them. The values say what an annotation is on.
 */
public class AnnotationTypeTestClasses {

    // two annotation types that annotate each other

    @Pong("Ping")
    @Retention(RetentionPolicy.RUNTIME)
    public @interface Ping {

        String value() default "default of Ping";

    }

    @Ping("Pong")
    @Retention(RetentionPolicy.RUNTIME)
    public @interface Pong {

        String value() default "default of Pong";

    }

    @Ping
    public static class PingUser {

    }

    // a longer cycle

    @Second("First")
    @Retention(RetentionPolicy.RUNTIME)
    public @interface First {

        String value();

    }

    @Third("Second")
    @Retention(RetentionPolicy.RUNTIME)
    public @interface Second {

        String value();

    }

    @First("Third")
    @Retention(RetentionPolicy.RUNTIME)
    public @interface Third {

        String value();

    }

    @First("FirstUser")
    public static class FirstUser {

    }

    // an annotation type that annotates itself

    @Self("Self")
    @Retention(RetentionPolicy.RUNTIME)
    public @interface Self {

        String value();

    }

    @Self("SelfUser")
    public static class SelfUser {

    }

    // a cycle in which one annotation type is inherited and the other isn't

    @NotPassedOn("PassedOn")
    @Inherited
    @Retention(RetentionPolicy.RUNTIME)
    public @interface PassedOn {

        String value();

    }

    @PassedOn("NotPassedOn")
    @Retention(RetentionPolicy.RUNTIME)
    public @interface NotPassedOn {

        String value();

    }

    @PassedOn("Base")
    @NotPassedOn("Base")
    public static class Base {

    }

    public static class Derived extends Base {

    }

    // a repeatable annotation type and its container annotate each other

    @Entries(@Entry("Entry"))
    @Repeatable(Entries.class)
    @Retention(RetentionPolicy.RUNTIME)
    public @interface Entry {

        String value();

    }

    @Entry("Entries")
    @Retention(RetentionPolicy.RUNTIME)
    public @interface Entries {

        Entry[] value();

    }

    @Entry("1")
    @Entry("2")
    public static class EntryUser {

    }

    // every retention policy

    @Retention(RetentionPolicy.RUNTIME)
    public @interface KeptAtRunTime {

    }

    @Retention(RetentionPolicy.CLASS)
    public @interface KeptInClassFile {

    }

    @Retention(RetentionPolicy.SOURCE)
    public @interface KeptInSource {

    }

    public @interface WithoutRetention {

    }

    @KeptAtRunTime
    @KeptInClassFile
    @KeptInSource
    @WithoutRetention
    public static class RetentionUser {

    }

}
