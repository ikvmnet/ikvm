package ikvm.tests.java.sun.misc;

import java.lang.*;
import java.lang.invoke.*;
import java.lang.reflect.*;

import sun.misc.Unsafe;

/**
 * Access to fields whose type isn't public. In a compiled assembly, .NET accesses them through a property.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class UnsafeTests {

    static class Hidden {

    }

    public static Hidden field = new Hidden();
    public static volatile Hidden volatileField = new Hidden();

    static Unsafe getUnsafe() throws Exception {
        Field f = Unsafe.class.getDeclaredField("theUnsafe");
        f.setAccessible(true);
        return (Unsafe)f.get(null);
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canAccessFieldOfHiddenTypeVolatile() throws Throwable {
        Unsafe u = getUnsafe();
        for (String name : new String[] { "field", "volatileField" }) {
            Field f = UnsafeTests.class.getDeclaredField(name);
            Object base = u.staticFieldBase(f);
            long offset = u.staticFieldOffset(f);

            Hidden first = new Hidden();
            u.putObjectVolatile(base, offset, first);
            if (u.getObjectVolatile(base, offset) != first)
                throw new Exception(name);

            Hidden second = new Hidden();
            u.putOrderedObject(base, offset, second);
            if (u.getObjectVolatile(base, offset) != second)
                throw new Exception(name);
        }
    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void canInvokeMethodHandlesOfVolatileFieldOfHiddenType() throws Throwable {
        MethodHandles.Lookup lookup = MethodHandles.lookup();
        MethodHandle setter = lookup.findStaticSetter(UnsafeTests.class, "volatileField", Hidden.class);
        MethodHandle getter = lookup.findStaticGetter(UnsafeTests.class, "volatileField", Hidden.class);

        Hidden value = new Hidden();
        setter.invokeExact(value);
        if ((Hidden)getter.invokeExact() != value)
            throw new Exception();
    }

}
