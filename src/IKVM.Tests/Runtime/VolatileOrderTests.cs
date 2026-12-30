using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// All threads agree on one order of the volatile accesses (JLS 17.4.4). If two threads store in one field each and then load the field of the other one, at
/// least one of them finds what the other has stored. A processor has to be told that by a memory barrier.
/// </summary>
[TestClass]
public class VolatileOrderTests
{

    const string Source = """
        import java.lang.invoke.*;
        import java.lang.reflect.Field;
        import java.util.concurrent.atomic.*;

        public class StoreAndLoad {

            static final int PAIRS = 10000, DISTANCE = 16;

            static final AtomicIntegerFieldUpdater<StoreAndLoad> NUMBER = AtomicIntegerFieldUpdater.newUpdater(StoreAndLoad.class, "number");
            static final AtomicReferenceFieldUpdater<StoreAndLoad, Object> OBJECT = AtomicReferenceFieldUpdater.newUpdater(StoreAndLoad.class, Object.class, "object");
            static final Field FIELD;
            static final MethodHandle SETTER = findSetter("number", int.class), GETTER = findGetter("number", int.class);
            static final MethodHandle BOOLEAN_SETTER = findSetter("flag", boolean.class), BOOLEAN_GETTER = findGetter("flag", boolean.class);
            static final MethodHandle BYTE_SETTER = findSetter("tiny", byte.class), BYTE_GETTER = findGetter("tiny", byte.class);
            static final MethodHandle SHORT_SETTER = findSetter("small", short.class), SHORT_GETTER = findGetter("small", short.class);
            static final MethodHandle CHAR_SETTER = findSetter("letter", char.class), CHAR_GETTER = findGetter("letter", char.class);
            static final MethodHandle FLOAT_SETTER = findSetter("fraction", float.class), FLOAT_GETTER = findGetter("fraction", float.class);

            static {
                try {
                    FIELD = StoreAndLoad.class.getDeclaredField("number");
                } catch (ReflectiveOperationException e) {
                    throw new Error(e);
                }
            }

            volatile int number;
            volatile Object object;
            volatile boolean flag;
            volatile byte tiny;
            volatile short small;
            volatile char letter;
            volatile float fraction;
            volatile long big;
            volatile int before, after;
            long p1, p2, p3, p4, p5, p6, p7, p8;        // so that no two objects are in the same cache line

            static MethodHandle findSetter(String name, Class<?> type) {
                try {
                    return MethodHandles.lookup().findSetter(StoreAndLoad.class, name, type);
                } catch (ReflectiveOperationException e) {
                    throw new Error(e);
                }
            }

            static MethodHandle findGetter(String name, Class<?> type) {
                try {
                    return MethodHandles.lookup().findGetter(StoreAndLoad.class, name, type);
                } catch (ReflectiveOperationException e) {
                    throw new Error(e);
                }
            }

            static StoreAndLoad[] first = new StoreAndLoad[PAIRS], second = new StoreAndLoad[PAIRS];
            static AtomicIntegerArray firstArray, secondArray;
            static final int[] firstResults = new int[PAIRS], secondResults = new int[PAIRS];
            static final AtomicInteger started = new AtomicInteger();

            public static void prepare() {
                for (int i = 0; i < PAIRS; i++) {
                    first[i] = new StoreAndLoad();
                    second[i] = new StoreAndLoad();
                }
                firstArray = new AtomicIntegerArray(PAIRS * DISTANCE);
                secondArray = new AtomicIntegerArray(PAIRS * DISTANCE);
            }

            // each of the two threads calls this once
            public static void run(String kind, boolean isFirst) throws Throwable {
                StoreAndLoad[] mine = isFirst ? first : second, others = isFirst ? second : first;
                AtomicIntegerArray myArray = isFirst ? firstArray : secondArray, otherArray = isFirst ? secondArray : firstArray;
                int[] results = isFirst ? firstResults : secondResults;

                started.incrementAndGet();
                while (started.get() % 2 != 0) { }

                if (kind.equals("AtomicIntegerArray"))
                    for (int i = 0; i < PAIRS; i++) { myArray.set(i * DISTANCE, 1); results[i] = otherArray.get(i * DISTANCE); }
                else
                    for (int i = 0; i < PAIRS; i++) results[i] = storeAndLoad(kind, mine[i], others[i]);
            }

            static int storeAndLoad(String kind, StoreAndLoad mine, StoreAndLoad other) throws Throwable {
                switch (kind) {
                    case "int": mine.number = 1; return other.number;
                    case "Object": mine.object = mine; return other.object != null ? 1 : 0;
                    case "boolean": mine.flag = true; return other.flag ? 1 : 0;
                    case "long": mine.big = 1; return (int) other.big;
                    case "two stores": mine.before = 1; mine.after = 1; return other.after;
                    case "AtomicIntegerFieldUpdater": NUMBER.set(mine, 1); return NUMBER.get(other);
                    case "AtomicReferenceFieldUpdater": OBJECT.set(mine, mine); return OBJECT.get(other) != null ? 1 : 0;
                    case "Field": FIELD.setInt(mine, 1); return other.number;
                    case "MethodHandle": SETTER.invokeExact(mine, 1); return (int) GETTER.invokeExact(other);
                    case "MethodHandle boolean": BOOLEAN_SETTER.invokeExact(mine, true); return (boolean) BOOLEAN_GETTER.invokeExact(other) ? 1 : 0;
                    case "MethodHandle byte": BYTE_SETTER.invokeExact(mine, (byte) 1); return (byte) BYTE_GETTER.invokeExact(other);
                    case "MethodHandle short": SHORT_SETTER.invokeExact(mine, (short) 1); return (short) SHORT_GETTER.invokeExact(other);
                    case "MethodHandle char": CHAR_SETTER.invokeExact(mine, (char) 1); return (char) CHAR_GETTER.invokeExact(other);
                    case "MethodHandle float": FLOAT_SETTER.invokeExact(mine, 1f); return (int) (float) FLOAT_GETTER.invokeExact(other);
                    default: throw new IllegalArgumentException(kind);
                }
            }

            // how often neither thread has found the store of the other
            public static int countMissedStores() {
                int n = 0;
                for (int i = 0; i < PAIRS; i++)
                    if (firstResults[i] == 0 && secondResults[i] == 0)
                        n++;
                return n;
            }

        }
        """;

    static Action prepare;
    static Action<string, bool> run;
    static Func<int> countMissedStores;

    /// <summary>
    /// Compiles and loads the class.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        var javac = new InMemoryCompiler([new InMemoryCodeUnit("StoreAndLoad", Source)]);
        javac.Compile();
        var type = LoadedClass.Load("StoreAndLoad", javac.GetClassBytes("StoreAndLoad")).GetRuntimeType();
        prepare = CreateDelegate<Action>(type, "prepare");
        run = CreateDelegate<Action<string, bool>>(type, "run");
        countMissedStores = CreateDelegate<Func<int>>(type, "countMissedStores");
    }

    /// <summary>
    /// Creates a delegate for a method of the class.
    /// </summary>
    /// <typeparam name="TDelegate"></typeparam>
    /// <param name="type"></param>
    /// <param name="name"></param>
    /// <returns></returns>
    static TDelegate CreateDelegate<TDelegate>(Type type, string name)
        where TDelegate : Delegate
    {
        return (TDelegate)Delegate.CreateDelegate(typeof(TDelegate), type.GetMethod(name, BindingFlags.Public | BindingFlags.Static));
    }

    /// <summary>
    /// The threads do that several hundred thousand times. Without a barrier they miss the stores of each other a few times in a hundred thousand, so nearly every
    /// run notices it.
    /// </summary>
    /// <param name="kind">What the threads store in and load from.</param>
    [TestMethod]
    [DataRow("int")]
    [DataRow("Object")]
    [DataRow("boolean")]
    [DataRow("long")]
    [DataRow("two stores")]
    [DataRow("AtomicIntegerArray")]
    [DataRow("AtomicIntegerFieldUpdater")]
    [DataRow("AtomicReferenceFieldUpdater")]
    [DataRow("Field")]
    [DataRow("MethodHandle")]
    [DataRow("MethodHandle boolean")]
    [DataRow("MethodHandle byte")]
    [DataRow("MethodHandle short")]
    [DataRow("MethodHandle char")]
    [DataRow("MethodHandle float")]
    public void OneThreadFindsStoreOfOther(string kind)
    {
        var missed = 0;
        for (var watch = Stopwatch.StartNew(); watch.ElapsedMilliseconds < 300;)
        {
            prepare();
            var second = Task.Factory.StartNew(() => run(kind, false), TaskCreationOptions.LongRunning);
            run(kind, true);
            second.Wait();
            missed += countMissedStores();
        }

        missed.Should().Be(0);
    }

}
