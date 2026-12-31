/*
  Copyright (C) 2005-2013 Jeroen Frijters

  This software is provided 'as-is', without any express or implied
  warranty.  In no event will the authors be held liable for any damages
  arising from the use of this software.

  Permission is granted to anyone to use this software for any purpose,
  including commercial applications, and to alter it and redistribute it
  freely, subject to the following restrictions:

  1. The origin of this software must not be misrepresented; you must not
     claim that you wrote the original software. If you use this software
     in a product, an acknowledgment in the product documentation would be
     appreciated but is not required.
  2. Altered source versions must be plainly marked as such, and must not be
     misrepresented as being the original software.
  3. This notice may not be removed or altered from any source distribution.

  Jeroen Frijters
  jeroen@frijters.net
  
*/
package ikvm.internal;

import ikvm.lang.CIL;
import java.io.Serializable;
import java.lang.annotation.Annotation;
import java.lang.reflect.Array;
import java.lang.reflect.GenericSignatureFormatError;
import java.lang.reflect.InvocationHandler;
import java.lang.reflect.Method;
import java.lang.reflect.Modifier;
import java.lang.reflect.Proxy;
import java.security.AccessController;
import java.security.PrivilegedAction;
import java.util.Arrays;
import java.util.Iterator;
import java.util.Map;
import java.util.HashMap;
import sun.reflect.annotation.AnnotationType;
import sun.reflect.annotation.TypeNotPresentExceptionProxy;

public abstract class AnnotationAttributeBase
    extends cli.System.Attribute
    implements Annotation, Serializable
{
    private final Class annotationType;
    private HashMap<String, Object> values;
    private Object[] definition;
    private boolean frozen;

    protected AnnotationAttributeBase(Class annotationType)
    {
        this.annotationType = annotationType;
    }

    protected final Object getValue(String name)
    {
        freeze();
        return values.get(name);
    }

    protected final byte getByteValue(String name)
    {
        freeze();
        return ((Byte)values.get(name)).byteValue();
    }

    protected final boolean getBooleanValue(String name)
    {
        freeze();
        return ((Boolean)values.get(name)).booleanValue();
    }

    protected final short getShortValue(String name)
    {
        freeze();
        return ((Short)values.get(name)).shortValue();
    }

    protected final char getCharValue(String name)
    {
        freeze();
        return ((Character)values.get(name)).charValue();
    }

    protected final int getIntValue(String name)
    {
        freeze();
        return ((Integer)values.get(name)).intValue();
    }

    protected final float getFloatValue(String name)
    {
        freeze();
        return ((Float)values.get(name)).floatValue();
    }

    protected final long getLongValue(String name)
    {
        freeze();
        return ((Long)values.get(name)).longValue();
    }

    protected final double getDoubleValue(String name)
    {
        freeze();
        return ((Double)values.get(name)).doubleValue();
    }

    protected final synchronized void setValue(String name, Object value)
    {
        if (frozen || definition != null)
        {
            throw new IllegalStateException("Annotation properties have already been defined");
        }
        try
        {
            Class type = annotationType.getMethod(name).getReturnType();
            if (type.isEnum())
            {
                value = Enum.valueOf(type, value.toString());
            }
            else if (type == Class.class)
            {
                value = ikvm.runtime.Util.getFriendlyClassFromType((cli.System.Type)value);
            }
            else if (type == boolean.class)
            {
                value = ikvm.lang.CIL.unbox_boolean(value);
            }
            else if (type == byte.class)
            {
                value = ikvm.lang.CIL.unbox_byte(value);
            }
            else if (type == short.class)
            {
                value = ikvm.lang.CIL.unbox_short(value);
            }
            else if (type == char.class)
            {
                value = ikvm.lang.CIL.unbox_char(value);
            }
            else if (type == int.class)
            {
                value = ikvm.lang.CIL.unbox_int(value);
            }
            else if (type == long.class)
            {
                value = ikvm.lang.CIL.unbox_long(value);
            }
            else if (type == float.class)
            {
                value = ikvm.lang.CIL.unbox_float(value);
            }
            else if (type == double.class)
            {
                value = ikvm.lang.CIL.unbox_double(value);
            }
            else if (type == String.class)
            {
                // no conversion needed
            }
            else if (type.isArray())
            {
                type = type.getComponentType();
                if(type.isEnum())
                {
                    cli.System.Array orgarray = (cli.System.Array)value;
                    Object[] array = (Object[])Array.newInstance(type, orgarray.get_Length());
                    for(int i = 0; i < array.length; i++)
                    {
                        array[i] = Enum.valueOf(type, orgarray.GetValue(i).toString());
                    }
                    value = array;
                }
                else if(type == Class.class)
                {
                    cli.System.Type[] orgarray = (cli.System.Type[])value;
                    Class[] array = new Class[orgarray.length];
                    for(int i = 0; i < array.length; i++)
                    {
                        array[i] = ikvm.runtime.Util.getFriendlyClassFromType(orgarray[i]);
                    }
                    value = array;
                }
                else
                {
                    // no conversion needed
                }
            }
            else
            {
                throw new InternalError("Invalid annotation type: " + type);
            }
            if(values == null)
            {
                values = new HashMap<String, Object>();
            }
            values.put(name, value);
        }
        catch (NoSuchMethodException x)
        {
            throw (NoSuchMethodError)new NoSuchMethodError().initCause(x);
        }
    }

    protected final synchronized void setDefinition(Object[] array)
    {
        if(frozen || definition != null)
        {
            throw new IllegalStateException("Annotation properties have already been defined");
        }
        definition = array;
    }

    @ikvm.lang.Internal
    public final Map getValues()
    {
        return values;
    }

    @ikvm.lang.Internal
    public final synchronized void freeze()
    {
        if(!frozen)
        {
            frozen = true;
            if(values == null)
            {
                values = new HashMap<String, Object>();
            }
            if(definition == null)
            {
                setDefaults(values, getDeclaredMethods(annotationType));
            }
            else
            {
                // TODO consider checking that the type matches
                // (or better yet (?), remove the first two redundant elements from the array)
                decodeValues(values, annotationType, annotationType.getClassLoader(), unescapeInvalidSurrogates(definition));
                definition = null;
            }
        }
    }

    private static native Object[] unescapeInvalidSurrogates(Object[] definition);

    /**
     * Returns the methods of an annotation type. A program that reads an annotation doesn't need the permission for that.
     */
    private static Method[] getDeclaredMethods(final Class annotationClass)
    {
        return AccessController.doPrivileged(new PrivilegedAction<Method[]>() {
            public Method[] run() {
                return annotationClass.getDeclaredMethods();
            }
        });
    }

    private static void decodeValues(HashMap map, Class annotationClass, ClassLoader loader, Object[] array)
    {
        Method[] methods = getDeclaredMethods(annotationClass);
        for (int i = 2; i < array.length; i += 2)
        {
            String name = (String)array[i];
            // values for members that are no longer present are ignored
            for (Method method : methods)
            {
                if (method.getName().equals(name) && method.getParameterCount() == 0)
                {
                    try
                    {
                        map.put(name, decodeElementValue(array[i + 1], method.getReturnType(), loader));
                    }
                    catch (IllegalAccessException x)
                    {
                        // TODO this probably isn't the right exception
                        throw new IncompatibleClassChangeError();
                    }
                    break;
                }
            }
        }
        setDefaults(map, methods);
    }

    private static void setDefaults(HashMap map, Method[] methods)
    {
        for (Method m : methods)
        {
            Object defaultValue = m.getDefaultValue();
            // TODO throw exception if default is missing for method that doesn't yet have a value
            if (defaultValue != null && !map.containsKey(m.getName()))
            {
                map.put(m.getName(), defaultValue);
            }
        }
    }

    private static Class classFromSig(ClassLoader loader, String name)
    {
        if (name.length() == 1)
        {
            switch (name.charAt(0))
            {
                case 'Z':
                    return Boolean.TYPE;
                case 'B':
                    return Byte.TYPE;
                case 'C':
                    return Character.TYPE;
                case 'S':
                    return Short.TYPE;
                case 'I':
                    return Integer.TYPE;
                case 'F':
                    return Float.TYPE;
                case 'J':
                    return Long.TYPE;
                case 'D':
                    return Double.TYPE;
                case 'V':
                    return Void.TYPE;
                default:
                    throw new GenericSignatureFormatError();
            }
        }

        if (!isValidTypeSig(name, 0, name.length()))
        {
            throw new GenericSignatureFormatError();
        }

        if (name.charAt(0) == 'L')
        {
            name = name.substring(1, name.length() - 1).replace('/', '.');
        }
        else // must be an array then
        {
            name = name.replace('/', '.');
        }
        try
        {
            return Class.forName(name, false, loader);
        }
        catch (ClassNotFoundException x)
        {
            throw new TypeNotPresentException(name, x);
        }
    }

    private static boolean isValidTypeSig(String sig, int start, int end)
    {
        if (start >= end)
        {
            return false;
        }
        switch (sig.charAt(start))
        {
            case 'L':
                return sig.indexOf(';', start + 1) == end - 1;
            case '[':
                while (sig.charAt(start) == '[')
                {
                    start++;
                    if (start == end)
                    {
                        return false;
                    }
                }
                return isValidTypeSig(sig, start, end);
            case 'B':
            case 'Z':
            case 'C':
            case 'S':
            case 'I':
            case 'J':
            case 'F':
            case 'D':
                return start == end - 1;
            default:
                return false;
        }
    }

    @ikvm.lang.Internal
    public static Object newAnnotation(ClassLoader loader, Object definition)
    {
        Object[] array = (Object[])definition;
        byte tag = CIL.unbox_byte(array[0]);
        if (tag != '@')
            throw new ClassCastException();
        Object classNameOrClass = array[1];
        Class annotationClass;
        if (classNameOrClass instanceof String)
        {
            annotationClass = classFromSig(loader, (String)classNameOrClass);
            if (!annotationClass.isAnnotation())
            {
                return null;
            }
            array[1] = annotationClass;
        }
        else
        {
            annotationClass = (Class)classNameOrClass;
        }
        HashMap map = new HashMap();
        decodeValues(map, annotationClass, loader, array);
        return annotationForMap(annotationClass, map);
    }

    /**
     * Makes an annotation as the JDK does. A program that reads it doesn't need the permission for that.
     */
    private static Annotation annotationForMap(final Class annotationClass, final Map memberValues)
    {
        return AccessController.doPrivileged(new PrivilegedAction<Annotation>() {
            public Annotation run() {
                return (Annotation) Proxy.newProxyInstance(
                    annotationClass.getClassLoader(), new Class<?>[] { annotationClass },
                    newAnnotationInvocationHandler(annotationClass, memberValues));
            }
        });
    }

    @ikvm.lang.Internal
    public static Object decodeElementValue(Object obj, Class type, ClassLoader loader)
        throws IllegalAccessException
    {
        if (obj instanceof Object[] && CIL.unbox_byte(((Object[])obj)[0]) == '?')
        {
            Throwable t;
            try
            {
                Object[] error = (Object[])obj;
                Class exception = Class.forName((String)error[1]);
                t = (Throwable)(error.length == 2
                    ? exception.newInstance()
                    : exception.getConstructor(String.class).newInstance(error[2]));
            }
            catch (Exception x)
            {
                t = x;
            }
            sun.misc.Unsafe.getUnsafe().throwException(t);
        }
        if (type == Byte.TYPE)
        {
            return new Byte(CIL.unbox_byte(obj));
        }
        else if (type == Boolean.TYPE)
        {
            return new Boolean(CIL.unbox_boolean(obj));
        }
        else if (type == Short.TYPE)
        {
            return new Short(CIL.unbox_short(obj));
        }
        else if (type == Character.TYPE)
        {
            return new Character(CIL.unbox_char(obj));
        }
        else if (type == Integer.TYPE)
        {
            return new Integer(CIL.unbox_int(obj));
        }
        else if (type == Float.TYPE)
        {
            return new Float(CIL.unbox_float(obj));
        }
        else if (type == Long.TYPE)
        {
            return new Long(CIL.unbox_long(obj));
        }
        else if (type == Double.TYPE)
        {
            return new Double(CIL.unbox_double(obj));
        }
        else if (type == String.class)
        {
            return (String)obj;
        }
        else if (type == Class.class)
        {
            Object[] array = (Object[])obj;
            byte tag = CIL.unbox_byte(array[0]);
            if (tag != 'c')
                throw new ClassCastException();
            try
            {
                return classFromSig(loader, (String)array[1]);
            }
            catch (TypeNotPresentException x)
            {
                return new TypeNotPresentExceptionProxy(x.typeName(), x);
            }
        }
        else if (type.isArray())
        {
            Object[] array = (Object[])obj;
            byte tag = CIL.unbox_byte(array[0]);
            if (tag != '[')
                throw new ClassCastException();
            type = type.getComponentType();
            Object dst = Array.newInstance(type, array.length - 1);
            for (int i = 0; i < array.length - 1; i++)
            {
                Object val = decodeElementValue(array[i + 1], type, loader);
                try
                {
                    Array.set(dst, i, val);
                }
                catch (IllegalArgumentException e)
                {
                    // JDKBUG emulate JDK bug
                    throw new ArrayStoreException(val.getClass().getName());
                }
            }
            return dst;
        }
        else if (type.isEnum())
        {
            Object[] array = (Object[])obj;
            byte tag = CIL.unbox_byte(array[0]);
            if (tag != 'e')
                throw new ClassCastException();
            Class enumClass;
            try
            {
                enumClass = classFromSig(loader, (String)array[1]);
            }
            catch (TypeNotPresentException x)
            {
                return new TypeNotPresentExceptionProxy(x.typeName(), x);
            }
            try
            {
                return Enum.valueOf(enumClass, (String)array[2]);
            }
            catch (IllegalArgumentException x)
            {
                throw new EnumConstantNotPresentException(enumClass, (String)array[2]);
            }
        }
        else // must be an annotation then
        {
            Object ann = newAnnotation(loader, obj);
            if (!type.isInstance(ann))
            {
                // JDKBUG if newAnnotation() returns null (because the class is not an annotation),
                // the next line will throw a NullPointerException (similar to the JDK)
                return newAnnotationTypeMismatchExceptionProxy(ann.getClass() + "[" + ann + "]");
            }
            return ann;
        }
    }

    private final Object writeReplace()
    {
        freeze();
        return annotationForMap(annotationType, values);
    }

    private static native InvocationHandler newAnnotationInvocationHandler(Class type, Map memberValues);
    private static native Object newAnnotationTypeMismatchExceptionProxy(String msg);

    public final Class<? extends Annotation> annotationType()
    {
        return annotationType;
    }

    public final boolean Equals(Object o)
    {
        return deepEquals(this, o);
    }

    public final int GetHashCode()
    {
        freeze();
        return hashCode(annotationType, values);
    }

    public final String ToString()
    {
        freeze();
        return toString(annotationType, values);
    }

    private static boolean equals(Annotation annotation, Object other)
    {
        Class type = annotation.annotationType();
        if (type.isInstance(other))
        {
            // not all declared methods, because javac adds one for each lambda in the constants of the annotation type
            for (Method member : AnnotationType.getInstance(type).members().values())
            {
                Object val = getMemberValue(annotation, member);
                if (val == null || ! deepEquals(val, getMemberValue(other, member)))
                {
                    return false;
                }
            }
            return true;
        }
        return false;
    }

    /**
     * Returns the value of a member of an annotation, or null if it can't be read. The annotation is an attribute, a proxy
     * from Java reflection, or an object of any other class that implements the annotation type.
     */
    private static Object getMemberValue(Object annotation, Method member)
    {
        try
        {
            if (annotation instanceof AnnotationAttributeBase)
            {
                return ((AnnotationAttributeBase)annotation).getValue(member.getName());
            }
            if (Proxy.isProxyClass(annotation.getClass()))
            {
                // the method of the proxy itself fails if the type of the member isn't public, as it does in the JDK
                return Proxy.getInvocationHandler(annotation).invoke(annotation, member, null);
            }
            // the annotation type doesn't have to be public
            if (! Modifier.isPublic(member.getDeclaringClass().getModifiers()))
            {
                member.setAccessible(true);
            }
            return member.invoke(annotation);
        }
        catch (Throwable t)
        {
            // Ignore exception, like the JDK
            return null;
        }
    }

    private static boolean deepEquals(Object o1, Object o2)
    {
        if (o1 == o2)
            return true;

        if (o1 == null || o2 == null)
            return false;

        if (o1 instanceof boolean[] && o2 instanceof boolean[])
            return Arrays.equals((boolean[]) o1, (boolean[]) o2);

        if (o1 instanceof byte[] && o2 instanceof byte[])
            return Arrays.equals((byte[]) o1, (byte[]) o2);

        if (o1 instanceof char[] && o2 instanceof char[])
            return Arrays.equals((char[]) o1, (char[]) o2);

        if (o1 instanceof short[] && o2 instanceof short[])
            return Arrays.equals((short[]) o1, (short[]) o2);

        if (o1 instanceof int[] && o2 instanceof int[])
            return Arrays.equals((int[]) o1, (int[]) o2);

        if (o1 instanceof float[] && o2 instanceof float[])
            return Arrays.equals((float[]) o1, (float[]) o2);

        if (o1 instanceof long[] && o2 instanceof long[])
            return Arrays.equals((long[]) o1, (long[]) o2);

        if (o1 instanceof double[] && o2 instanceof double[])
            return Arrays.equals((double[]) o1, (double[]) o2);

        if (o1 instanceof Object[] && o2 instanceof Object[])
        {
            Object[] a1 = (Object[]) o1;
            Object[] a2 = (Object[]) o2;
            if (a1.length != a2.length)
                return false;

            for (int i = 0; i < a1.length; i++)
            {
                if (! deepEquals(a1[i], a2[i]))
                    return false;
            }
            return true;
        }

        // the equals method of the JDK's own annotations fails if the annotation type has a lambda
        if (o1 instanceof Annotation)
            return equals((Annotation) o1, o2);

        return o1.equals(o2);
    }

    private static int deepHashCode(Object obj)
    {
        if (obj instanceof boolean[])
            return Arrays.hashCode((boolean[]) obj);

        if (obj instanceof byte[])
            return Arrays.hashCode((byte[]) obj);

        if (obj instanceof char[])
            return Arrays.hashCode((char[]) obj);

        if (obj instanceof short[])
            return Arrays.hashCode((short[]) obj);

        if (obj instanceof int[])
            return Arrays.hashCode((int[]) obj);

        if (obj instanceof float[])
            return Arrays.hashCode((float[]) obj);

        if (obj instanceof long[])
            return Arrays.hashCode((long[]) obj);

        if (obj instanceof double[])
            return Arrays.hashCode((double[]) obj);

        if (obj instanceof Object[])
            return Arrays.hashCode((Object[]) obj);

        return obj.hashCode();
    }

    private static int hashCode(Class type, Map memberValues)
    {
        int h = 0;
        Iterator iter = memberValues.keySet().iterator();
        while (iter.hasNext())
        {
            Object key = iter.next();
            Object val = memberValues.get(key);
            h += deepHashCode(val) ^ 127 * key.hashCode();
        }
        return h;
    }

    private static String deepToString(Object obj)
    {
        if (obj instanceof boolean[])
            return Arrays.toString((boolean[]) obj);

        if (obj instanceof byte[])
            return Arrays.toString((byte[]) obj);

        if (obj instanceof char[])
            return Arrays.toString((char[]) obj);

        if (obj instanceof short[])
            return Arrays.toString((short[]) obj);

        if (obj instanceof int[])
            return Arrays.toString((int[]) obj);

        if (obj instanceof float[])
            return Arrays.toString((float[]) obj);

        if (obj instanceof long[])
            return Arrays.toString((long[]) obj);

        if (obj instanceof double[])
            return Arrays.toString((double[]) obj);

        if (obj instanceof Object[])
            return Arrays.toString((Object[]) obj);

        return obj.toString();
    }

    private static String toString(Class type, Map memberValues)
    {
        StringBuffer sb = new StringBuffer();
        sb.append('@').append(type.getName()).append('(');
        String sep = "";
        Iterator iter = memberValues.keySet().iterator();
        while (iter.hasNext())
        {
            Object key = iter.next();
            Object val = memberValues.get(key);
            sb.append(sep).append(key).append('=').append(deepToString(val));
            sep = ", ";
        }
        sb.append(')');
        return sb.toString();
    }
}
