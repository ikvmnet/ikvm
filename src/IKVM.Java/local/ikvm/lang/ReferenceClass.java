package ikvm.lang;

import java.lang.annotation.*;

/**
 * Says that a class was generated from a .NET type to compile against, as a reference assembly is from an assembly in .NET.
 * It has the members of the type, but not their code, so it can't be loaded unless it also has {@link ClassForwardedTo}.
 */

@Documented
@Retention(RetentionPolicy.CLASS)
@Target({ ElementType.TYPE })
public @interface ReferenceClass
{

    /**
     * The assembly qualified name of the type, for example
     * {@code "org.example.Outer+Inner, Example, Version=1.0.0.0, Culture=neutral, PublicKeyToken=null"}.
     */
    String value();

}
