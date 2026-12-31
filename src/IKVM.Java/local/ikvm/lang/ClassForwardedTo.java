package ikvm.lang;

import java.lang.annotation.*;

/**
 * Says that a class stands for a type of a .NET assembly, as {@code TypeForwardedToAttribute} does in .NET. When a class
 * loader defines the class, it gets that type instead, and the rest of the class file is ignored.
 *
 * <p>Java code has to know the type by the name of the class. The option {@code --class-forwarding} of {@code ikvmstub}
 * makes a JAR of such classes from an assembly.
 */

@Documented
@Retention(RetentionPolicy.CLASS)
@Target({ ElementType.TYPE })
public @interface ClassForwardedTo
{

    /**
     * The assembly qualified name of the type, for example
     * {@code "org.example.Outer+Inner, Example, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null"}.
     */
    String value();

}
