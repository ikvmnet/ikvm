using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime
{

    [TestClass]
    public class DefaultInterfaceMethodTests
    {

        [TestMethod]
        public void ShouldResolveOverlappingDefaultImplementation()
        {
            var code = @"

public class TestClass {

    public static interface CommandInteractionPayload {

        int getValue();

    }

    public static interface CommandInteraction extends CommandInteractionPayload {

    }

    public static interface CommandInteractionPayloadMixin extends CommandInteractionPayload {

        @Override
        default int getValue() {
            return 1;
        }

    }

    public static class CommandInteractionImpl implements CommandInteraction, CommandInteractionPayloadMixin {
        
    }

    public static interface SlashCommandInteraction extends CommandInteraction {

    }

    public static class SlashCommandInteractionImpl extends CommandInteractionImpl implements SlashCommandInteraction {
        
    }

}

";
            var unit = new InMemoryCodeUnit("TestClass", code);
            var compiler = new InMemoryCompiler(new[] { unit });
            compiler.Compile();

            var clazz = compiler.GetClass("TestClass$SlashCommandInteractionImpl");
            var ctor = clazz.getConstructor();
            dynamic test = ctor.newInstance(System.Array.Empty<object>());
            ((int)test.getValue()).Should().Be(1);
        }

        /// <summary>
        /// Classes with a superclass from another assembly, that of the class library, which has inherited a method from an interface.
        /// </summary>
        const string LibrarySuperclasses = """
            import java.util.*;
            import java.util.concurrent.*;
            import java.util.function.*;

            public class LibrarySuperclasses {

                static final StringBuilder calls = new StringBuilder();

                public interface Counted<E> extends Collection<E> {

                    @Override
                    default boolean removeIf(Predicate<? super E> filter) {
                        calls.append("Counted ");
                        return false;
                    }

                }

                /** AbstractCollection has inherited removeIf from Collection. */
                static class Empty extends AbstractCollection<String> implements Counted<String> {

                    public Iterator<String> iterator() { return Collections.emptyIterator(); }

                    public int size() { return 0; }

                }

                static class EmptySubclass extends Empty {

                }

                /** Every way to call the method finds the one of Counted. */
                public static String defaultMethodIsOverridden() {
                    Empty empty = new Empty();
                    empty.removeIf(s -> true);
                    ((AbstractCollection<String>) empty).removeIf(s -> true);
                    ((Collection<String>) empty).removeIf(s -> true);
                    new EmptySubclass().removeIf(s -> true);
                    return calls.toString();
                }

                public interface Direct extends Executor {

                    @Override
                    default void execute(Runnable command) {
                        calls.append("Direct ");
                        command.run();
                    }

                }

                /** AbstractExecutorService has inherited execute from Executor, where it is abstract. */
                static class DirectExecutorService extends AbstractExecutorService implements Direct {

                    public void shutdown() { }

                    public List<Runnable> shutdownNow() { return null; }

                    public boolean isShutdown() { return false; }

                    public boolean isTerminated() { return false; }

                    public boolean awaitTermination(long timeout, TimeUnit unit) { return true; }

                }

                /** The code of AbstractExecutorService calls the method of Direct. */
                public static String abstractMethodIsImplemented() {
                    new DirectExecutorService().submit(() -> calls.append("run"));
                    return calls.toString();
                }

                /** AbstractMap has inherited merge from Map, whose version isn't atomic. */
                static class Counters extends AbstractMap<String, Integer> implements ConcurrentMap<String, Integer> {

                    final ConcurrentMap<String, Integer> map = new ConcurrentHashMap<>();

                    public Set<Entry<String, Integer>> entrySet() { return map.entrySet(); }

                    public Integer put(String key, Integer value) {
                        calls.append("put ");
                        return map.put(key, value);
                    }

                    public Integer putIfAbsent(String key, Integer value) {
                        calls.append("putIfAbsent ");
                        return map.putIfAbsent(key, value);
                    }

                    public boolean replace(String key, Integer oldValue, Integer newValue) {
                        calls.append("replace ");
                        return map.replace(key, oldValue, newValue);
                    }

                    public Integer replace(String key, Integer value) { return map.replace(key, value); }

                    public boolean remove(Object key, Object value) { return map.remove(key, value); }

                }

                /** The method of ConcurrentMap changes a value only if no other thread has changed it. */
                public static String concurrentMapStaysAtomic() {
                    Counters counters = new Counters();
                    counters.merge("a", 1, Integer::sum);
                    ((Map<String, Integer>) counters).merge("a", 1, Integer::sum);
                    return calls.toString() + counters;
                }

                /** AbstractList has inherited spliterator from List, which overrides that of Collection. */
                static class Letters extends AbstractList<String> implements Collection<String> {

                    public String get(int index) { return "a"; }

                    public int size() { return 1; }

                }

                /** Naming the less specific interface once more changes nothing. */
                public static String superclassKeepsMoreSpecificMethod() {
                    return "ordered: " + new Letters().spliterator().hasCharacteristics(Spliterator.ORDERED);
                }

                /** ArrayList has a removeIf of its own. */
                static class Names extends ArrayList<String> implements Counted<String> {

                }

                /** A method that a superclass declares goes before any default method. */
                public static String superclassKeepsItsOwnMethod() {
                    Names names = new Names();
                    names.add("a");
                    return "removed: " + names.removeIf(s -> true) + calls;
                }

            }
            """;

        /// <summary>
        /// A class inherits the default method of its own interface instead of a less specific one that its superclass in another assembly has inherited.
        /// But a more specific method, or one that a superclass declares, stays.
        /// </summary>
        /// <param name="method"></param>
        /// <param name="expected"></param>
        [TestMethod]
        [DataRow("defaultMethodIsOverridden", "Counted Counted Counted Counted ")]
        [DataRow("abstractMethodIsImplemented", "Direct run")]
        [DataRow("concurrentMapStaysAtomic", "putIfAbsent replace {a=2}")]
        [DataRow("superclassKeepsMoreSpecificMethod", "ordered: true")]
        [DataRow("superclassKeepsItsOwnMethod", "removed: true")]
        public void ShouldInheritMostSpecificMethodBelowLibraryClass(string method, string expected)
        {
            var compiler = new InMemoryCompiler([new InMemoryCodeUnit("LibrarySuperclasses", LibrarySuperclasses)]);
            compiler.Compile();
            compiler.GetClass("LibrarySuperclasses").getMethod(method).invoke(null).Should().Be(expected);
        }

        /// <summary>
        /// Interfaces that extend one that isn't public. Each of them has a copy of the method that it inherits from there.
        /// </summary>
        static readonly InMemoryCodeUnit[] InterfacesWithCopies =
        [
            new("library.Hidden", "package library; interface Hidden { default String greet() { return \"hi\"; } }"),
            new("library.First", "package library; public interface First extends Hidden { }"),
            new("library.Second", "package library; public interface Second extends Hidden { }"),
            new("library.Polite", "package library; public interface Polite extends Hidden { default String greet() { return \"good morning\"; } }"),
            new("library.Both", "package library; public interface Both extends Hidden, Polite { }"),
            new("library.FirstBase", "package library; public class FirstBase implements First { }"),
            new("library.HiddenAbstract", "package library; interface HiddenAbstract { String greet(); }"),
            new("library.Abstract", "package library; public interface Abstract extends HiddenAbstract { }"),
            new("library.Loud", "package library; public interface Loud extends HiddenAbstract { default String greet() { return \"HELLO\"; } }"),
        ];

        /// <summary>
        /// The copy of a method isn't another method. So it is in no conflict with a more specific one, in whatever order a class names its interfaces.
        /// </summary>
        /// <param name="host"></param>
        /// <param name="expected"></param>
        [TestMethod]
        [DataRow("class Host implements First, Second", "hi")]
        [DataRow("class Host implements First, Polite", "good morning")]
        [DataRow("class Host implements Polite, First", "good morning")]
        [DataRow("class Host implements Both", "good morning")]
        [DataRow("class Host extends FirstBase implements Polite, Second", "good morning")]
        [DataRow("class Host implements Abstract, Loud", "HELLO")]
        [DataRow("class Host implements Loud, Abstract", "HELLO")]
        public void ShouldInheritMostSpecificMethodInAnyOrder(string host, string expected)
        {
            var source = $$"""package application; import library.*; public {{host}} { public static String call() { return new Host().greet(); } }""";
            var compiler = new InMemoryCompiler([.. InterfacesWithCopies, new InMemoryCodeUnit("application.Host", source)]);
            compiler.Compile();
            compiler.GetClass("application.Host").getMethod("call").invoke(null).Should().Be(expected);
        }

    }

}
