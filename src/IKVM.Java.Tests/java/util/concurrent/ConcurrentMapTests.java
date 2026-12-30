package ikvm.tests.java.java.util.concurrent;

import java.util.*;
import java.util.concurrent.*;

/**
 * The default methods of ConcurrentMap are atomic, those of Map aren't. AbstractMap is in the assembly of the class library and has inherited
 * those of Map.
 */
@cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestClassAttribute.Annotation()
public class ConcurrentMapTests {

    /**
     * A map that only has the atomic methods to change it. Its put throws an UnsupportedOperationException.
     */
    static class AtomicMap<K, V> extends AbstractMap<K, V> implements ConcurrentMap<K, V> {

        final ConcurrentMap<K, V> map = new ConcurrentHashMap<>();

        public Set<Entry<K, V>> entrySet() {
            return map.entrySet();
        }

        public V putIfAbsent(K key, V value) {
            return map.putIfAbsent(key, value);
        }

        public boolean remove(Object key, Object value) {
            return map.remove(key, value);
        }

        public boolean replace(K key, V oldValue, V newValue) {
            return map.replace(key, oldValue, newValue);
        }

        public V replace(K key, V value) {
            return map.replace(key, value);
        }

    }

    @cli.Microsoft.VisualStudio.TestTools.UnitTesting.TestMethodAttribute.Annotation()
    public void subclassOfAbstractMapHasAtomicMethods() {
        AtomicMap<String, Integer> map = new AtomicMap<>();
        map.merge("a", 1, Integer::sum);
        map.merge("a", 1, Integer::sum);
        map.computeIfAbsent("b", k -> 1);
        map.compute("b", (k, v) -> v + 2);

        if (!map.toString().equals("{a=2, b=3}"))
            throw new AssertionError("expected {a=2, b=3}, but got " + map);
    }

}
