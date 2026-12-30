package ikvm.tests.java.java.lang.reflect;

import java.io.IOException;
import java.lang.annotation.*;
import java.lang.reflect.*;
import java.util.StringJoiner;

/**
 * Reflection can return a type together with its annotations, for example with Method.getAnnotatedReturnType. For a class
 * without annotations the answer is the type alone.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class AnnotatedTypeTests {

    @Retention(RetentionPolicy.RUNTIME)
    @Target(ElementType.TYPE_USE)
    @interface Mark {

        String value();

    }

    static class WithoutAnnotations extends Thread implements Runnable, Cloneable {

        long field;

        WithoutAnnotations(String name, int[] numbers) {

        }

        String method(int number, Object[] objects) throws IOException {
            return null;
        }

    }

    static class WithAnnotations extends @Mark("superclass") Thread implements Runnable, @Mark("interface") Cloneable {

        @Mark("field") long field;

        WithAnnotations(@Mark("name") String name, int[] numbers) {

        }

        @Mark("return") String method(@Mark("this") WithAnnotations this, int number, Object @Mark("array") [] objects) throws @Mark("exception") IOException {
            return null;
        }

    }

    /**
     * Returns the names of the types, each followed by its annotations.
     */
    static String describe(AnnotatedType... types) {
        StringJoiner names = new StringJoiner(", ");
        for (AnnotatedType type : types) {
            String name = type.getType().getTypeName();
            for (Annotation annotation : type.getAnnotations())
                name += " @" + ((Mark) annotation).value();

            names.add(name);
        }

        return names.toString();
    }

    static void assertTypes(String expected, AnnotatedType... actual) {
        if (!describe(actual).equals(expected))
            throw new AssertionError("expected " + expected + ", but got " + describe(actual));
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void classWithoutAnnotationsReturnsTypes() throws Exception {
        Class<?> c = WithoutAnnotations.class;
        assertTypes("java.lang.Thread", c.getAnnotatedSuperclass());
        assertTypes("java.lang.Runnable, java.lang.Cloneable", c.getAnnotatedInterfaces());
        assertTypes("long", c.getDeclaredField("field").getAnnotatedType());

        Constructor<?> constructor = c.getDeclaredConstructor(String.class, int[].class);
        assertTypes(c.getName(), constructor.getAnnotatedReturnType());
        assertTypes("java.lang.String, int[]", constructor.getAnnotatedParameterTypes());

        Method method = c.getDeclaredMethod("method", int.class, Object[].class);
        assertTypes("java.lang.String", method.getAnnotatedReturnType());
        assertTypes(c.getName(), method.getAnnotatedReceiverType());
        assertTypes("int, java.lang.Object[]", method.getAnnotatedParameterTypes());
        assertTypes("java.io.IOException", method.getAnnotatedExceptionTypes());
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void classWithAnnotationsReturnsTypesAndAnnotations() throws Exception {
        Class<?> c = WithAnnotations.class;
        assertTypes("java.lang.Thread @superclass", c.getAnnotatedSuperclass());
        assertTypes("java.lang.Runnable, java.lang.Cloneable @interface", c.getAnnotatedInterfaces());
        assertTypes("long @field", c.getDeclaredField("field").getAnnotatedType());

        Constructor<?> constructor = c.getDeclaredConstructor(String.class, int[].class);
        assertTypes(c.getName(), constructor.getAnnotatedReturnType());
        assertTypes("java.lang.String @name, int[]", constructor.getAnnotatedParameterTypes());

        Method method = c.getDeclaredMethod("method", int.class, Object[].class);
        assertTypes("java.lang.String @return", method.getAnnotatedReturnType());
        assertTypes(c.getName() + " @this", method.getAnnotatedReceiverType());
        assertTypes("int, java.lang.Object[] @array", method.getAnnotatedParameterTypes());
        assertTypes("java.io.IOException @exception", method.getAnnotatedExceptionTypes());
    }

}
