using System;
using System.Collections.Generic;

using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Tests.Linking;

using static IKVM.Tests.Runtime.FakeClrType;

namespace IKVM.Tests.Runtime;

/// <summary>
/// What <see cref="FakeCompilerSystem"/> compiles against: the Java types of the verifier's tests, and .NET types and
/// methods that belong to no reflection library.
/// </summary>
sealed class FakeContext
{

    static readonly FakeClrType s_void = BuiltIn("System.Void");
    static readonly FakeClrType s_boolean = BuiltIn("System.Boolean");
    static readonly FakeClrType s_int32 = BuiltIn("System.Int32");
    static readonly FakeClrType s_int64 = BuiltIn("System.Int64");
    static readonly FakeClrType s_single = BuiltIn("System.Single");
    static readonly FakeClrType s_double = BuiltIn("System.Double");
    static readonly FakeClrType s_object = BuiltIn("System.Object");
    static readonly FakeClrType s_string = BuiltIn("System.String");
    static readonly FakeClrType s_exception = Class("System.Exception");
    static readonly FakeClrType s_array = Class("System.Array");
    static readonly FakeClrType s_runtimeTypeHandle = ValueType("System.RuntimeTypeHandle");
    static readonly FakeClrType s_byteCodeHelper = Class("IKVM.Runtime.ByteCodeHelper");
    static readonly FakeClrType s_mapFlags = ValueType("IKVM.Runtime.ByteCodeHelper/MapFlags");
    static readonly FakeClrType s_indyCallSite = Class("IKVM.Runtime.IndyCallSite`1");
    static readonly FakeClrType s_javaClass = Class("java.lang.Class");
    static readonly FakeClrType s_javaThrowable = Class("java.lang.Throwable");
    static readonly FakeClrType s_javaMethodType = Class("java.lang.invoke.MethodType");
    static readonly FakeClrType s_javaMethodHandle = Class("java.lang.invoke.MethodHandle");
    static readonly FakeClrType s_javaCallSite = Class("java.lang.invoke.CallSite");
    static readonly FakeClrType s_callerID = Class("ikvm.internal.CallerID");

    /// <summary>
    /// Gets the type system that reads and verifies the class files.
    /// </summary>
    public TestJvmTypeSystem Jvm { get; } = new(false);

    /// <summary>
    /// Gets the .NET types of the Java types, to which a test adds those of its classes.
    /// </summary>
    public Dictionary<TestJavaType, FakeClrType> ClrTypes { get; } = new()
    {
        [TestTypes.PrimitiveVoid] = s_void,
        [TestTypes.PrimitiveBoolean] = s_boolean,
        [TestTypes.PrimitiveByte] = BuiltIn("System.Byte"),
        [TestTypes.PrimitiveChar] = BuiltIn("System.Char"),
        [TestTypes.PrimitiveShort] = BuiltIn("System.Int16"),
        [TestTypes.PrimitiveInt] = s_int32,
        [TestTypes.PrimitiveLong] = s_int64,
        [TestTypes.PrimitiveFloat] = s_single,
        [TestTypes.PrimitiveDouble] = s_double,
        [TestTypes.Object] = s_object,
        [TestTypes.String] = s_string,
        [TestTypes.Throwable] = s_exception,
        [TestTypes.Class] = s_javaClass,
        [TestTypes.MethodHandle] = s_javaMethodHandle,
        [TestTypes.MethodType] = s_javaMethodType,
    };

    public FakeClrType GetCoreType(CoreType type) => type switch
    {
        CoreType.Object => s_object,
        CoreType.Exception => s_exception,
        CoreType.Array => s_array,
        CoreType.Int32 => s_int32,
        CoreType.Boolean => s_boolean,
        _ => throw new ArgumentOutOfRangeException(nameof(type)),
    };

    public FakeClrMethod GetHelperMethod(HelperMethod method) => method switch
    {
        HelperMethod.DynamicLoadMethodType => FakeClrMethod.Static(s_javaMethodType, s_byteCodeHelper, "DynamicLoadMethodType", s_javaMethodType.MakeByRefType(), s_string, s_callerID),
        HelperMethod.DynamicLoadMethodHandle => FakeClrMethod.Static(s_javaMethodHandle, s_byteCodeHelper, "DynamicLoadMethodHandle", s_javaMethodHandle.MakeByRefType(), s_int32, s_string, s_string, s_string, s_callerID),
        HelperMethod.DynamicMapException => FakeClrMethod.Static(s_exception, s_byteCodeHelper, "DynamicMapException", s_exception, s_mapFlags, s_javaClass),
        HelperMethod.DynamicNewCheckOnly => FakeClrMethod.Static(s_void, s_byteCodeHelper, "DynamicNewCheckOnly", s_javaClass),
        HelperMethod.DynamicMultianewarray => FakeClrMethod.Static(s_object, s_byteCodeHelper, "DynamicMultianewarray", s_int32.MakeArrayType(), s_javaClass),
        HelperMethod.DynamicNewarray => FakeClrMethod.Static(s_object, s_byteCodeHelper, "DynamicNewarray", s_int32, s_javaClass),
        HelperMethod.DynamicAaload => FakeClrMethod.Static(s_object, s_byteCodeHelper, "DynamicAaload", s_object, s_int32),
        HelperMethod.DynamicAastore => FakeClrMethod.Static(s_void, s_byteCodeHelper, "DynamicAastore", s_object, s_int32, s_object),
        HelperMethod.DynamicCast => FakeClrMethod.Static(s_object, s_byteCodeHelper, "DynamicCast", s_object, s_javaClass),
        HelperMethod.DynamicInstanceOf => FakeClrMethod.Static(s_boolean, s_byteCodeHelper, "DynamicInstanceOf", s_object, s_javaClass),
        HelperMethod.Multianewarray => FakeClrMethod.Static(s_object, s_byteCodeHelper, "multianewarray", s_runtimeTypeHandle, s_int32.MakeArrayType()),
        HelperMethod.MultianewarrayGhost => FakeClrMethod.Static(s_object, s_byteCodeHelper, "multianewarray_ghost", s_runtimeTypeHandle, s_int32.MakeArrayType()),
        HelperMethod.F2i => FakeClrMethod.Static(s_int32, s_byteCodeHelper, "f2i", s_single),
        HelperMethod.D2i => FakeClrMethod.Static(s_int32, s_byteCodeHelper, "d2i", s_double),
        HelperMethod.F2l => FakeClrMethod.Static(s_int64, s_byteCodeHelper, "f2l", s_single),
        HelperMethod.D2l => FakeClrMethod.Static(s_int64, s_byteCodeHelper, "d2l", s_double),
        HelperMethod.L2f => FakeClrMethod.Static(s_single, s_byteCodeHelper, "l2f", s_int64),
        HelperMethod.KeepAlive => FakeClrMethod.Static(s_void, Class("System.GC"), "KeepAlive", s_object),
        HelperMethod.SuppressFillInStackTrace => FakeClrMethod.Static(s_void, s_javaThrowable, "__<suppressFillInStackTrace>"),
        HelperMethod.FixateException => FakeClrMethod.Static(s_exception, s_javaThrowable, "__<fixate>", s_exception),
        HelperMethod.UnmapException => FakeClrMethod.Static(s_exception, s_javaThrowable, "__<unmap>", s_exception),
        HelperMethod.ObjectGetType => FakeClrMethod.Instance(Class("System.Type"), s_object, "GetType"),
        HelperMethod.ObjectToString => FakeClrMethod.Instance(s_string, s_object, "ToString"),
        HelperMethod.GetTypeFromHandle => FakeClrMethod.Static(Class("System.Type"), Class("System.Type"), "GetTypeFromHandle", s_runtimeTypeHandle),
        HelperMethod.MonitorEnter => FakeClrMethod.Static(s_void, Class("System.Threading.Monitor"), "Enter", s_object),
        HelperMethod.MonitorExit => FakeClrMethod.Static(s_void, Class("System.Threading.Monitor"), "Exit", s_object),
        HelperMethod.ArrayClone => FakeClrMethod.Instance(s_object, s_array, "Clone"),
        HelperMethod.ArrayGetLength => FakeClrMethod.Instance(s_int32, s_array, "get_Length"),
        _ => throw new ArgumentOutOfRangeException(nameof(method)),
    };

    public FakeClrMethod GetHelperMethod(GenericHelperMethod method, FakeClrType typeArgument)
    {
        var definition = method switch
        {
            GenericHelperMethod.MapException => FakeClrMethod.Static(MethodParameter, s_byteCodeHelper, "MapException", s_exception, s_mapFlags),
            GenericHelperMethod.AnewarrayGhost => FakeClrMethod.Static(MethodParameter.MakeArrayType(), s_byteCodeHelper, "anewarray_ghost", s_int32, s_runtimeTypeHandle),
            GenericHelperMethod.LoadMethodType => FakeClrMethod.Static(s_javaMethodType, s_byteCodeHelper, "LoadMethodType"),
            GenericHelperMethod.LinkIndyCallSite => FakeClrMethod.Static(s_void, s_byteCodeHelper, "LinkIndyCallSite", s_indyCallSite.MakeGenericType(MethodParameter).MakeByRefType(), s_javaCallSite, s_exception),
            GenericHelperMethod.DynamicLinkIndyCallSite => FakeClrMethod.Static(s_void, s_byteCodeHelper, "DynamicLinkIndyCallSite", s_indyCallSite.MakeGenericType(MethodParameter).MakeByRefType(), s_javaCallSite, s_exception, s_string, s_callerID),
            GenericHelperMethod.DynamicBinderMemberLookup => FakeClrMethod.Static(MethodParameter, s_byteCodeHelper, "DynamicBinderMemberLookup", s_int32, s_string, s_string, s_string, s_callerID),
            _ => throw new ArgumentOutOfRangeException(nameof(method)),
        };

        return definition.MakeGenericMethod(typeArgument);
    }

}
