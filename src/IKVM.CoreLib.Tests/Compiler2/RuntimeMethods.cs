using System;
using System.Runtime.CompilerServices;
using System.Threading;

using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using CallSite = IKVM.CoreLib.Tests.Compiler2.JavaClasses.CallSite;
using Unsafe = IKVM.CoreLib.Tests.Compiler2.JavaClasses.Unsafe;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// The methods of the runtime that compiled code calls. They have the names of <see cref="HelperMethod"/> and
/// <see cref="GenericHelperMethod"/>, or those that they have in Java.
/// </summary>
public static class RuntimeMethods
{

    /// <summary>
    /// Stands for java.lang.Object.getClass.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static Type getClass(object value) => value.GetType();

    /// <summary>
    /// Stands for java.lang.Object.clone.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    [JavaFlags(ClassFileAccessFlags.Protected)]
    public static object clone(object value) => value;

    /// <summary>
    /// Stands for the clone method of java.lang.Throwable, which in .NET isn't a subclass of java.lang.Object.
    /// </summary>
    /// <param name="exception"></param>
    /// <returns></returns>
    [JavaFlags(ClassFileAccessFlags.Protected)]
    public static object cloneException(Exception exception) => exception;

    /// <summary>
    /// Stands for the private method of <see cref="Named"/>. In .NET a private method of an interface is static.
    /// </summary>
    /// <param name="self"></param>
    [JavaFlags(ClassFileAccessFlags.Private)]
    public static void secret(Named self) => Lib.say("secret");

    /// <summary>
    /// Stands for java.lang.Throwable.fillInStackTrace.
    /// </summary>
    /// <param name="exception"></param>
    /// <returns></returns>
    public static Exception fillInStackTrace(Exception exception) => exception;

    /// <summary>
    /// Stands for java.lang.Throwable.initCause.
    /// </summary>
    /// <param name="exception"></param>
    /// <param name="cause"></param>
    /// <returns></returns>
    public static Exception initCause(Exception exception, Exception cause)
    {
        ((IncompatibleClassChangeError)exception).Cause = cause;
        return exception;
    }

    /// <summary>
    /// Stands for java.lang.Class.desiredAssertionStatus.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    public static bool desiredAssertionStatus(Type type) => true;

    /// <summary>
    /// Initializes a class.
    /// </summary>
    /// <param name="type"></param>
    public static void RunClassConstructor(RuntimeTypeHandle type) => RuntimeHelpers.RunClassConstructor(type);

    /// <summary>
    /// Gets what identifies the caller of a method.
    /// </summary>
    /// <returns></returns>
    public static object GetCallerID() => typeof(Subject);

    /// <summary>
    /// Gets what identifies the host class as the caller of a method.
    /// </summary>
    /// <returns></returns>
    public static object GetHostCallerID() => typeof(Subject);

    /// <summary>
    /// Gets a class that couldn't be loaded when the method was compiled.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    public static Type GetDynamicClass(string name) => typeof(object);

    /// <summary>
    /// Makes sure that an object is of a type.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="value"></param>
    /// <returns></returns>
    public static T AssertType<T>(object value) => value is null or T ? (T)value! : throw new JavaError("java.lang.IncompatibleClassChangeError");

    #region Intrinsics

    /// <summary>
    /// Is called instead of <see cref="Unsafe.getInt"/> if the offset is known.
    /// </summary>
    /// <param name="self"></param>
    /// <param name="target"></param>
    /// <param name="offset"></param>
    /// <returns></returns>
    public static int getIntAtKnownOffset(Unsafe self, object target, long offset) => (int)offset;

    /// <summary>
    /// Is called instead of <see cref="Unsafe.getInt"/> if the offset is known and the call can't be executed several times.
    /// </summary>
    /// <param name="self"></param>
    /// <param name="target"></param>
    /// <param name="offset"></param>
    /// <returns></returns>
    public static int getIntOnce(Unsafe self, object target, long offset) => (int)offset;

    /// <summary>
    /// Is called instead of <see cref="Unsafe.getObject"/> if the offset is known.
    /// </summary>
    /// <param name="self"></param>
    /// <param name="array"></param>
    /// <param name="offset"></param>
    /// <returns></returns>
    public static object getObjectAtKnownOffset(Unsafe self, object array, long offset) => ((object[])array)[offset];

    #endregion

    #region Volatile fields

    /// <summary>
    /// Loads a volatile field that .NET can't access with a single instruction.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static long getVolatileLong(Subject value) => Interlocked.Read(ref value.volatileLong);

    /// <summary>
    /// Stores into such a field.
    /// </summary>
    /// <param name="target"></param>
    /// <param name="value"></param>
    public static void setVolatileLong(Subject target, long value) => Interlocked.Exchange(ref target.volatileLong, value);

    #endregion

    #region Numbers

    /// <summary>
    /// Converts a long to a float.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static float L2f(long value) => value;

    /// <summary>
    /// Converts a float to an int.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static int F2i(float value) => (int)value;

    /// <summary>
    /// Converts a double to an int.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static int D2i(double value) => (int)value;

    /// <summary>
    /// Converts a float to a long.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static long F2l(float value) => (long)value;

    /// <summary>
    /// Converts a double to a long.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    public static long D2l(double value) => (long)value;

    #endregion

    #region Exceptions

    /// <summary>
    /// Maps an exception. It becomes null if it isn't of the type then.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="exception"></param>
    /// <param name="flags"></param>
    /// <returns></returns>
    public static T? MapException<T>(Exception exception, int flags) where T : Exception => exception as T;

    /// <summary>
    /// Maps an exception. It becomes null if it isn't of a type that couldn't be loaded when the method was compiled.
    /// </summary>
    /// <param name="exception"></param>
    /// <param name="flags"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public static Exception? DynamicMapException(Exception exception, int flags, Type type) => type.IsInstanceOfType(exception) ? exception : null;

    /// <summary>
    /// Maps an exception back before it is thrown.
    /// </summary>
    /// <param name="exception"></param>
    /// <returns></returns>
    public static Exception UnmapException(Exception exception) => exception;

    /// <summary>
    /// Lets the next exception have no stack trace yet.
    /// </summary>
    public static void SuppressFillInStackTrace()
    {

    }

    /// <summary>
    /// Keeps an exception from being mapped.
    /// </summary>
    /// <param name="exception"></param>
    /// <returns></returns>
    public static Exception FixateException(Exception exception) => exception;

    #endregion

    #region Objects

    /// <summary>
    /// Locks an object, and says so.
    /// </summary>
    /// <param name="value"></param>
    public static void MonitorEnter(object value)
    {
        Monitor.Enter(value);
        Lib.say("lock");
    }

    /// <summary>
    /// Releases an object, and says so.
    /// </summary>
    /// <param name="value"></param>
    public static void MonitorExit(object value)
    {
        Monitor.Exit(value);
        Lib.say("unlock");
    }

    /// <summary>
    /// Creates an array with several dimensions.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="lengths"></param>
    /// <returns></returns>
    public static object Multianewarray(RuntimeTypeHandle type, int[] lengths) => CreateArray(Type.GetTypeFromHandle(type)!, lengths, 0);

    /// <summary>
    /// Creates an array with several dimensions of a ghost interface.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="lengths"></param>
    /// <returns></returns>
    public static object MultianewarrayGhost(RuntimeTypeHandle type, int[] lengths) => CreateArray(typeof(object[][]), lengths, 0);

    /// <summary>
    /// Creates an array, and the arrays in it.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="lengths"></param>
    /// <param name="dimension"></param>
    /// <returns></returns>
    static Array CreateArray(Type type, int[] lengths, int dimension)
    {
        var array = Array.CreateInstance(type.GetElementType()!, lengths[dimension]);
        if (dimension + 1 < lengths.Length)
            for (var i = 0; i < array.Length; i++)
                array.SetValue(CreateArray(type.GetElementType()!, lengths, dimension + 1), i);

        return array;
    }

    /// <summary>
    /// Creates an array of a ghost interface.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="length"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public static T[] AnewarrayGhost<T>(int length, RuntimeTypeHandle type) => new T[length];

    #endregion

    #region Classes that couldn't be loaded

    /// <summary>
    /// Finds out whether an object can be created.
    /// </summary>
    /// <param name="type"></param>
    public static void DynamicNewCheckOnly(Type type)
    {

    }

    /// <summary>
    /// Creates an array.
    /// </summary>
    /// <param name="length"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public static object DynamicNewarray(int length, Type type) => Array.CreateInstance(type, length);

    /// <summary>
    /// Creates an array with several dimensions.
    /// </summary>
    /// <param name="lengths"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public static object DynamicMultianewarray(int[] lengths, Type type) => Array.CreateInstance(type, lengths[0]);

    /// <summary>
    /// Loads an object from an array.
    /// </summary>
    /// <param name="array"></param>
    /// <param name="index"></param>
    /// <returns></returns>
    public static object DynamicAaload(object array, int index) => ((object[])array)[index];

    /// <summary>
    /// Stores an object in an array.
    /// </summary>
    /// <param name="array"></param>
    /// <param name="index"></param>
    /// <param name="value"></param>
    public static void DynamicAastore(object array, int index, object value) => ((object[])array)[index] = value;

    /// <summary>
    /// Casts an object.
    /// </summary>
    /// <param name="value"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public static object DynamicCast(object value, Type type) => type.IsInstanceOfType(value) ? value : throw new InvalidCastException();

    /// <summary>
    /// Tests the class of an object.
    /// </summary>
    /// <param name="value"></param>
    /// <param name="type"></param>
    /// <returns></returns>
    public static bool DynamicInstanceOf(object value, Type type) => type.IsInstanceOfType(value);

    /// <summary>
    /// Finds a member, and returns a delegate that uses it.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="kind"></param>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="signature"></param>
    /// <param name="callerID"></param>
    /// <returns></returns>
    public static T DynamicBinderMemberLookup<T>(int kind, string className, string name, string signature, object callerID) where T : Delegate => throw new MissingMemberException(className, name);

    /// <summary>
    /// Finds a method type.
    /// </summary>
    /// <param name="cache"></param>
    /// <param name="signature"></param>
    /// <param name="callerID"></param>
    /// <returns></returns>
    public static object DynamicLoadMethodType(ref object cache, string signature, object callerID) => cache ??= new MethodType(null);

    /// <summary>
    /// Finds a method handle.
    /// </summary>
    /// <param name="cache"></param>
    /// <param name="kind"></param>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="signature"></param>
    /// <param name="callerID"></param>
    /// <returns></returns>
    public static Delegate DynamicLoadMethodHandle(ref object cache, int kind, string className, string name, string signature, object callerID) => throw new MissingMemberException(className, name);

    #endregion

    #region Dynamic call sites

    /// <summary>
    /// Creates a call site. Here it is the delegate that it calls.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="target">The delegate for the stub, which it calls at first.</param>
    /// <returns></returns>
    public static T CreateCallSite<T>(T target) where T : Delegate => target;

    /// <summary>
    /// Gets what a call site calls.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="site"></param>
    /// <returns></returns>
    public static T GetTarget<T>(T site) where T : Delegate => site;

    /// <summary>
    /// Gets the method type that a delegate type stands for.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <returns></returns>
    public static object LoadMethodType<T>() where T : Delegate => new MethodType(typeof(T));

    /// <summary>
    /// Stores what a bootstrap method has returned, or throws the exception.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="site"></param>
    /// <param name="callSite"></param>
    /// <param name="exception"></param>
    public static void LinkIndyCallSite<T>(ref T site, object? callSite, Exception? exception) where T : Delegate => site = callSite is CallSite { Target: T target } ? target : throw exception ?? new InvalidCastException();

    /// <summary>
    /// Does the same if the signature contains a class that couldn't be loaded.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="site"></param>
    /// <param name="callSite"></param>
    /// <param name="exception"></param>
    /// <param name="signature"></param>
    /// <param name="callerID"></param>
    public static void DynamicLinkIndyCallSite<T>(ref T site, object? callSite, Exception? exception, string signature, object callerID) where T : Delegate => LinkIndyCallSite(ref site, callSite, exception);

    #endregion

}
