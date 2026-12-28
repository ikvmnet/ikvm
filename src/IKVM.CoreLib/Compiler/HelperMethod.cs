namespace IKVM.CoreLib.Compiler;

/// <summary>
/// A method of the runtime or of the base class library that compiled code calls. The generic ones are
/// <see cref="GenericHelperMethod"/>.
/// </summary>
/// <remarks>
/// The <c>Dynamic</c> methods are for a type that could not be loaded when the method was compiled. The code loads it when
/// it runs, and passes its 'java.lang.Class', or an array of the type. <see cref="DynamicLoadMethodType"/> and
/// <see cref="DynamicLoadMethodHandle"/> load the types themselves, and every method handle constant uses the latter.
/// </remarks>
internal enum HelperMethod
{

    /// <summary>
    /// <c>ByteCodeHelper.DynamicLoadMethodType</c>: loads a method type constant that names such a type.
    /// </summary>
    DynamicLoadMethodType,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicLoadMethodHandle</c>: loads a method handle constant.
    /// </summary>
    DynamicLoadMethodHandle,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicMapException</c>: maps a caught exception, for a handler that catches such a type.
    /// </summary>
    DynamicMapException,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicNewCheckOnly</c>: checks that such a type can be instantiated, and runs its static
    /// initializer.
    /// </summary>
    DynamicNewCheckOnly,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicMultianewarray</c>: creates a multidimensional array. The class passed is that of the array
    /// itself.
    /// </summary>
    DynamicMultianewarray,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicNewarray</c>: creates an array of such a type. The class passed is that of an element.
    /// </summary>
    DynamicNewarray,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicAaload</c>: loads an element of an array of such a type.
    /// </summary>
    DynamicAaload,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicAastore</c>: stores an element in an array of such a type.
    /// </summary>
    DynamicAastore,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicCast</c>: casts a reference, which must not be null, to such a type.
    /// </summary>
    DynamicCast,

    /// <summary>
    /// <c>ByteCodeHelper.DynamicInstanceOf</c>: tests whether a reference, which must not be null, is an instance of such a
    /// type.
    /// </summary>
    DynamicInstanceOf,

    /// <summary>
    /// <c>ByteCodeHelper.multianewarray</c>: creates a multidimensional array.
    /// </summary>
    Multianewarray,

    /// <summary>
    /// <c>ByteCodeHelper.multianewarray_ghost</c>: creates a multidimensional array of a ghost interface.
    /// </summary>
    MultianewarrayGhost,

    /// <summary>
    /// <c>ByteCodeHelper.l2f</c>: converts a long to a float as Java does.
    /// </summary>
    L2f,

    /// <summary>
    /// <c>ByteCodeHelper.f2i</c>: converts a float to an int as Java does.
    /// </summary>
    F2i,

    /// <summary>
    /// <c>ByteCodeHelper.d2i</c>: converts a double to an int as Java does.
    /// </summary>
    D2i,

    /// <summary>
    /// <c>ByteCodeHelper.f2l</c>: converts a float to a long as Java does.
    /// </summary>
    F2l,

    /// <summary>
    /// <c>ByteCodeHelper.d2l</c>: converts a double to a long as Java does.
    /// </summary>
    D2l,

    /// <summary>
    /// <c>System.GC.KeepAlive</c>: keeps an object with a finalizer alive while its constructor runs.
    /// </summary>
    KeepAlive,

    /// <summary>
    /// <c>java.lang.Throwable.__&lt;suppressFillInStackTrace&gt;</c>: makes the next constructor of 'java.lang.Throwable' on this
    /// thread leave out its call to 'fillInStackTrace'. Only such a constructor clears that again, so call it right before one.
    /// </summary>
    SuppressFillInStackTrace,

    /// <summary>
    /// <c>java.lang.Throwable.__&lt;fixate&gt;</c>: keeps a .NET exception that Java code creates from being mapped to a Java
    /// exception when it is caught. It is only for an exception that was just created.
    /// </summary>
    FixateException,

    /// <summary>
    /// <c>java.lang.Throwable.__&lt;unmap&gt;</c>: unmaps an exception before it is thrown.
    /// </summary>
    UnmapException,

    /// <summary>
    /// <c>System.Object.GetType</c>.
    /// </summary>
    ObjectGetType,

    /// <summary>
    /// <c>System.Object.ToString</c>.
    /// </summary>
    ObjectToString,

    /// <summary>
    /// <c>System.Type.GetTypeFromHandle</c>.
    /// </summary>
    GetTypeFromHandle,

    /// <summary>
    /// <c>System.Threading.Monitor.Enter(object)</c>.
    /// </summary>
    MonitorEnter,

    /// <summary>
    /// <c>System.Threading.Monitor.Exit(object)</c>.
    /// </summary>
    MonitorExit,

    /// <summary>
    /// <c>System.Array.Clone</c>.
    /// </summary>
    ArrayClone,

    /// <summary>
    /// <c>System.Array.Length</c>, its getter.
    /// </summary>
    ArrayGetLength,

}
