using System;

using IKVM.ByteCode;

#if IMPORTER
using IKVM.Reflection;
using IKVM.Reflection.Emit;

using Type = IKVM.Reflection.Type;
#else
using System.Reflection;
using System.Reflection.Emit;
#endif

namespace IKVM.Runtime;

/// <summary>
/// The .NET class that is being written for a Java class. The code of a method goes into the code emitter, and what the
/// code needs outside of the method goes into the class: fields, helper types and stubs.
/// </summary>
/// <remarks>
/// <para>
/// The JVM keeps the objects that the constants of a class resolve to, such as a 'java.lang.invoke.MethodType' or the call
/// site of an 'invokedynamic'. A .NET constant is only a number or a string, so the class gets a static field for each of
/// these.
/// </para>
/// <para>
/// The methods of the class share these. A <c>Get</c> member returns what the class has already, or defines it. A
/// <c>Define</c> member defines something new each time, so the compiler notes the result in a value of
/// <see cref="GetValue"/> if other code can use it too.
/// </para>
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TJvmMethod">The representation of a JVM method.</typeparam>
internal interface ICompilingClass<TJvmType, TJvmMethod>
    where TJvmType : class
    where TJvmMethod : class
{

    #region Values that the class holds

    /// <summary>
    /// Loads the caller identity of the class.
    /// </summary>
    /// <param name="dynamic">Whether to find the caller at run time instead, as the methods of compiled lambda forms do.</param>
    void EmitCallerID(CodeEmitter il, bool dynamic);

    /// <summary>
    /// Loads the caller identity of the host class.
    /// </summary>
    void EmitHostCallerID(CodeEmitter il);

    /// <summary>
    /// Loads the 'java.lang.Class' of <paramref name="type"/>, an unloadable type, loading it at run time.
    /// </summary>
    /// <param name="dynamicCallerID">Whether to find the caller at run time, as the methods of compiled lambda forms do.</param>
    void EmitDynamicClassLiteral(CodeEmitter il, TJvmType type, bool dynamicCallerID);

    /// <summary>
    /// Loads a live object that was injected into the constant pool.
    /// </summary>
    void EmitLiveObjectLoad(CodeEmitter il, object value);

    #endregion

    #region Helper types, stubs and fields

    /// <summary>
    /// Gets the value of type <typeparamref name="T"/> stored under <paramref name="key"/> for the class, creating it if
    /// there is none.
    /// </summary>
    T GetValue<T>(int key) where T : class, new();

    /// <summary>
    /// Gets the stub through which the class calls <paramref name="method"/> non-virtually. If the .NET type of the class is an
    /// interface, the stub is a static method, which takes the object as its first argument.
    /// </summary>
    MethodInfo GetInvokeSpecialStub(TJvmMethod method);

    /// <summary>
    /// Emits the 'invokedynamic' whose constant is <paramref name="handle"/>, if 'java.lang.invoke.LambdaMetafactory' would
    /// link it.
    /// </summary>
    /// <returns><c>true</c> if code was emitted for the instruction.</returns>
    bool EmitLambdaMetafactory(CodeEmitter il, InvokeDynamicConstantHandle handle);

    /// <summary>
    /// Defines a type to hold the call site of an 'invokedynamic'.
    /// </summary>
    TypeBuilder DefineIndyCallSiteType();

    /// <summary>
    /// Defines a type to hold a method type constant.
    /// </summary>
    TypeBuilder DefineMethodTypeConstantType(MethodTypeConstantHandle handle);

    /// <summary>
    /// Defines a method that dispatches a dynamically bound call.
    /// </summary>
    MethodBuilder DefineMethodHandleDispatchStub(Type returnType, Type[] parameterTypes);

    /// <summary>
    /// Defines a static field for the delegate, of type <paramref name="fieldType"/>, through which a stub uses a member that is
    /// bound at run time.
    /// </summary>
    FieldBuilder DefineMethodHandleInvokeCacheField(Type fieldType);

    /// <summary>
    /// Defines a static field that caches a method handle constant, which is resolved at run time.
    /// </summary>
    FieldBuilder DefineDynamicMethodHandleCacheField();

    /// <summary>
    /// Defines a static field that caches a method type constant that is resolved at run time, because it names a type that
    /// could not be loaded.
    /// </summary>
    FieldBuilder DefineDynamicMethodTypeCacheField();

    #endregion

}
