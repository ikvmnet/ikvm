package ikvm.tests.runtime;

import java.beans.Introspector;
import java.io.ByteArrayInputStream;
import java.io.ByteArrayOutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.io.ObjectInputStream;
import java.io.ObjectOutputStream;
import java.io.ObjectStreamClass;
import java.io.Serializable;
import java.lang.annotation.Retention;
import java.lang.annotation.RetentionPolicy;
import java.lang.invoke.MethodHandle;
import java.lang.invoke.MethodHandleProxies;
import java.lang.invoke.MethodHandles;
import java.lang.invoke.MethodType;
import java.lang.reflect.Field;
import java.lang.reflect.Method;
import java.lang.reflect.Proxy;
import java.net.URL;
import java.net.URLClassLoader;
import java.security.AccessController;
import java.security.PrivilegedAction;
import java.util.Arrays;
import java.util.EnumMap;
import java.util.EnumSet;
import java.util.HashMap;
import java.util.ListResourceBundle;
import java.util.Map;
import java.util.ResourceBundle;
import java.util.WeakHashMap;
import java.util.concurrent.Callable;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;
import java.util.concurrent.TimeUnit;
import java.util.concurrent.atomic.AtomicIntegerFieldUpdater;
import java.util.concurrent.atomic.AtomicReferenceFieldUpdater;
import java.util.function.Function;
import java.util.function.Supplier;
import java.util.stream.Collectors;
import java.util.stream.IntStream;

/**
 * Every public method uses the classes in this file in another way. The tests load them with a new class loader for
 * each of the methods, and expect it to go away with its classes.
 */
public class ClassUnloadingTests
{

    @Retention(RetentionPolicy.RUNTIME)
    @interface Mark
    {

        String value() default "x";

        Class<?> type() default Sample.class;

    }

    interface Shape
    {

        double area();

        default String text()
        {
            return "area " + area();
        }

        static Shape unit()
        {
            return () -> 1;
        }

    }

    enum Color
    {

        RED
        {
            int number() { return 1; }
        },

        GREEN
        {
            int number() { return 2; }
        };

        abstract int number();

    }

    static class Base implements Serializable
    {

        int id = 7;

        protected int twice()
        {
            return id * 2;
        }

        int packagePrivate()
        {
            return id;
        }

    }

    @Mark("sample")
    public static class Sample extends Base implements Shape, Comparable<Sample>, Cloneable
    {

        static final ThreadLocal<Sample> LOCAL = new ThreadLocal<Sample>();
        static final Map<String, Sample> CACHE = new HashMap<>();
        static Sample last;
        static int count;

        volatile int number;
        volatile Sample next;
        private String name = "n";

        public String getName()
        {
            return name;
        }

        public void setName(String value)
        {
            name = value;
        }

        @Mark
        public double area()
        {
            return 2;
        }

        public int compareTo(Sample other)
        {
            return id - other.id;
        }

        int packagePrivate()
        {
            return super.packagePrivate() + 1;
        }

        public Sample clone() throws CloneNotSupportedException
        {
            return (Sample)super.clone();
        }

        class Inner
        {

            int get()
            {
                return id + twice();
            }

        }

    }

    static class Generic<T extends Comparable<T>>
    {

        T max(T a, T b)
        {
            return a.compareTo(b) > 0 ? a : b;
        }

    }

    static class Finalized
    {

        static volatile int finalized;

        protected void finalize()
        {
            finalized++;
            Sample.CACHE.put("f" + finalized, new Sample());
            Sample.last = Sample.CACHE.get("f1");
        }

    }

    static class OwnException extends RuntimeException
    {

    }

    public static class Bundle extends ListResourceBundle
    {

        protected Object[][] getContents()
        {
            return new Object[][] { { "key", "text" } };
        }

    }

    public static Object load()
    {
        return "loaded";
    }

    public static Object statics()
    {
        Sample.last = new Sample();
        Sample.CACHE.put("a", Sample.last);
        return ++Sample.count + Sample.CACHE.size();
    }

    public static Object threadLocal()
    {
        Sample.LOCAL.set(new Sample());
        return Sample.LOCAL.get().id;
    }

    public static Object inner()
    {
        return new Sample().new Inner().get() + new Sample().packagePrivate();
    }

    public static Object generics()
    {
        return new Generic<Sample>().max(new Sample(), new Sample()).id + " " + Sample.class.getGenericInterfaces()[1];
    }

    public static Object enums()
    {
        EnumMap<Color, Integer> map = new EnumMap<>(Color.class);
        for (Color c : Color.values())
            map.put(c, c.number());

        switch (Color.valueOf("GREEN"))
        {
            case GREEN:
                return map.toString() + EnumSet.allOf(Color.class);
            default:
                return "?";
        }
    }

    public static Object lambdas()
    {
        int captured = 3;
        Function<Integer, Integer> add = x -> x + captured;
        Supplier<Sample> create = Sample::new;
        return add.apply(4) + create.get().text() + Shape.unit().text();
    }

    public static Object streams()
    {
        return IntStream.range(0, 50).mapToObj(i -> new Sample()).collect(Collectors.groupingBy(s -> s.id, Collectors.counting()));
    }

    public static Object proxies()
    {
        Shape shape = (Shape)Proxy.newProxyInstance(Sample.class.getClassLoader(), new Class<?>[] { Shape.class }, (proxy, method, args) -> method.getName().equals("area") ? (Object)5.0 : "text");
        return shape.area() + shape.text();
    }

    public static Object annotations()
    {
        Mark mark = Sample.class.getAnnotation(Mark.class);
        return mark.value() + mark.type().getSimpleName() + Sample.class.getDeclaredAnnotations().length;
    }

    public static Object reflection() throws Exception
    {
        Sample sample = Sample.class.getConstructor().newInstance();
        Method get = Sample.class.getMethod("getName");
        Field name = Sample.class.getDeclaredField("name");
        name.setAccessible(true);

        // more than 15 calls, after which a field gets a faster accessor
        for (int i = 0; i < 40; i++)
            name.set(sample, name.get(sample) + "" + ((String)get.invoke(sample)).length());

        return sample.name.length();
    }

    public static Object methodHandles() throws Throwable
    {
        MethodHandles.Lookup lookup = MethodHandles.lookup();
        MethodHandle get = lookup.findVirtual(Sample.class, "getName", MethodType.methodType(String.class));
        MethodHandle create = lookup.findConstructor(Sample.class, MethodType.methodType(void.class));
        Callable<?> bound = MethodHandleProxies.asInterfaceInstance(Callable.class, get.bindTo(new Sample()));
        return (String)get.invokeExact(new Sample()) + get.invoke((Object)create.invoke()) + get.invokeWithArguments(new Sample()) + bound.call();
    }

    public static Object beans() throws Exception
    {
        return Introspector.getBeanInfo(Sample.class).getPropertyDescriptors().length;
    }

    public static Object serialization() throws Exception
    {
        ByteArrayOutputStream bytes = new ByteArrayOutputStream();
        try (ObjectOutputStream out = new ObjectOutputStream(bytes))
        {
            out.writeObject(new Sample());
        }

        try (ObjectInputStream in = new ObjectInputStream(new ByteArrayInputStream(bytes.toByteArray()))
        {

            protected Class<?> resolveClass(ObjectStreamClass desc) throws IOException, ClassNotFoundException
            {
                return Class.forName(desc.getName(), false, Sample.class.getClassLoader());
            }

        })
        {
            return ((Sample)in.readObject()).id;
        }
    }

    public static Object fieldUpdaters()
    {
        Sample sample = new Sample();
        AtomicIntegerFieldUpdater.newUpdater(Sample.class, "number").addAndGet(sample, 3);
        AtomicReferenceFieldUpdater.newUpdater(Sample.class, Sample.class, "next").compareAndSet(sample, null, sample);
        return sample.next.number;
    }

    public static Object threads() throws Exception
    {
        int[] result = new int[1];
        Thread thread = new Thread(() ->
        {
            Sample.LOCAL.set(new Sample());
            result[0] = Sample.LOCAL.get().id;
        });

        thread.start();
        thread.join();
        return result[0];
    }

    public static Object executors() throws Exception
    {
        ExecutorService executor = Executors.newFixedThreadPool(2);
        try
        {
            return executor.submit(() -> new Sample().id).get();
        }
        finally
        {
            executor.shutdown();
            executor.awaitTermination(10, TimeUnit.SECONDS);
        }
    }

    public static Object exceptions()
    {
        try
        {
            // not a string literal: .NET 8 to 10 can leave out the check when they optimize a cast of one
            Object o = new Object();
            return ((Sample)o).id;
        }
        catch (ClassCastException e)
        {
            return e.getStackTrace().length > 1;
        }
    }

    public static Object ownExceptions()
    {
        try
        {
            throw new OwnException();
        }
        catch (OwnException e)
        {
            return e.getClass().getSimpleName() + e.getStackTrace()[0].getMethodName();
        }
    }

    public static Object arrays()
    {
        Sample[][] samples = new Sample[2][3];
        samples[1][2] = new Sample();
        Shape[] shapes = { samples[1][2] };
        Arrays.sort(samples[1], (x, y) -> 0);
        return samples.getClass().getSimpleName() + shapes.length;
    }

    public static Object clones() throws Exception
    {
        return new Sample().clone().id;
    }

    public static Object monitors()
    {
        synchronized (Sample.class)
        {
            synchronized (new Sample())
            {
                return Thread.holdsLock(Sample.class);
            }
        }
    }

    public static Object privileged()
    {
        return AccessController.doPrivileged((PrivilegedAction<Object>)() -> Sample.class.getProtectionDomain() == Base.class.getProtectionDomain());
    }

    public static Object classValues()
    {
        return new ClassValue<String>()
        {

            protected String computeValue(Class<?> c)
            {
                return c.getSimpleName();
            }

        }.get(Sample.class);
    }

    public static Object weakMaps()
    {
        WeakHashMap<Class<?>, Object> map = new WeakHashMap<>();
        map.put(Sample.class, "value");
        return map.get(Sample.class);
    }

    public static Object resources() throws Exception
    {
        try (InputStream in = Sample.class.getResourceAsStream("ClassUnloadingTests.class"))
        {
            return in.read();
        }
    }

    public static Object resourceBundles()
    {
        return ResourceBundle.getBundle(Bundle.class.getName()).getString("key");
    }

    public static Object finalizers()
    {
        for (int i = 0; i < 20; i++)
            new Finalized();

        return "made";
    }

    /**
     * Defines this class once more in a class loader whose parent has defined it as well.
     */
    public static Object childLoader() throws Exception
    {
        URL url = ClassUnloadingTests.class.getProtectionDomain().getCodeSource().getLocation();
        ClassLoader loader = new URLClassLoader(new URL[] { url }, ClassUnloadingTests.class.getClassLoader())
        {

            protected Class<?> loadClass(String name, boolean resolve) throws ClassNotFoundException
            {
                synchronized (getClassLoadingLock(name))
                {
                    if (name.equals(ClassUnloadingTests.class.getName()) == false)
                        return super.loadClass(name, resolve);

                    Class<?> c = findLoadedClass(name);
                    return c != null ? c : findClass(name);
                }
            }

        };

        Class<?> c = loader.loadClass(ClassUnloadingTests.class.getName());
        return (c != ClassUnloadingTests.class) + "" + c.getMethod("load").invoke(null);
    }

}
