using System;

using IKVM.ByteCode;
using IKVM.CoreLib.Diagnostics;

namespace IKVM.CoreLib.Compiler;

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
/// <c>Define</c> member defines something new each time, so the compiler has to note the result if other code can use it
/// too. The existing compiler does that in a value of <see cref="GetValue"/>.
/// </para>
/// </remarks>
/// <typeparam name="TJvmType">The representation of a JVM type.</typeparam>
/// <typeparam name="TJvmMethod">The representation of a JVM method.</typeparam>
/// <typeparam name="TCodeEmitter">The code emitter that code is written to.</typeparam>
/// <typeparam name="TClrType">The representation of a .NET type.</typeparam>
/// <typeparam name="TClrField">The representation of a .NET field.</typeparam>
/// <typeparam name="TClrMethod">The representation of a .NET method or constructor.</typeparam>
internal interface ICompilingClass<TJvmType, TJvmMethod, TCodeEmitter, TClrType, TClrField, TClrMethod>
    where TJvmType : notnull
    where TJvmMethod : class
    where TCodeEmitter : class
    where TClrType : notnull
    where TClrField : class
    where TClrMethod : class
{

    /// <summary>
    /// Gets where to report what is wrong with the code of the class.
    /// </summary>
    IDiagnosticHandler Diagnostics { get; }

    #region Values that the class holds

    /// <summary>
    /// Loads the caller identity of the class.
    /// </summary>
    /// <param name="dynamic">Whether to find the caller at run time instead, as the methods of compiled lambda forms do.</param>
    void EmitCallerID(TCodeEmitter il, bool dynamic);

    /// <summary>
    /// Loads the caller identity of the host class.
    /// </summary>
    void EmitHostCallerID(TCodeEmitter il);

    /// <summary>
    /// Loads the 'java.lang.Class' of <paramref name="type"/>, an unloadable type, loading it at run time.
    /// </summary>
    /// <param name="dynamicCallerID">Whether to find the caller at run time, as the methods of compiled lambda forms do.</param>
    void EmitDynamicClassLiteral(TCodeEmitter il, TJvmType type, bool dynamicCallerID);

    /// <summary>
    /// Loads a live object that was injected into the constant pool.
    /// </summary>
    void EmitLiveObjectLoad(TCodeEmitter il, object value);

    /// <summary>
    /// Gets the static field that holds a method type constant, a 'java.lang.invoke.MethodType'. It is in a helper type, whose
    /// static initializer creates the method type.
    /// </summary>
    TClrField GetMethodTypeField(MethodTypeConstantHandle handle);

    /// <summary>
    /// Gets the static field that caches a method type constant that is resolved at run time, because it names a type that
    /// could not be loaded.
    /// </summary>
    TClrField GetMethodTypeCacheField(MethodTypeConstantHandle handle);

    /// <summary>
    /// Gets the static field that caches a method handle constant, which is resolved at run time.
    /// </summary>
    TClrField GetMethodHandleCacheField(MethodHandleConstantHandle handle);

    #endregion

    #region Helper types and stubs

    /// <summary>
    /// Gets the value of type <typeparamref name="T"/> stored under <paramref name="key"/> for the class, creating it if
    /// there is none.
    /// </summary>
    T GetValue<T>(int key) where T : class, new();

    /// <summary>
    /// Gets the stub through which the class calls <paramref name="method"/> non-virtually.
    /// </summary>
    TClrMethod GetInvokeSpecialStub(TJvmMethod method);

    /// <summary>
    /// Emits the 'invokedynamic' whose constant is <paramref name="handle"/>, if 'java.lang.invoke.LambdaMetafactory' would
    /// link it.
    /// </summary>
    /// <returns><c>true</c> if code was emitted for the instruction.</returns>
    bool EmitLambdaMetafactory(TCodeEmitter il, InvokeDynamicConstantHandle handle);

    /// <summary>
    /// Defines the helper type of an 'invokedynamic' call site: the static field that holds the call site, the static
    /// initializer that creates it, and the bootstrap stub, which links the call site when it is first called.
    /// </summary>
    /// <param name="delegateType">The delegate type of the call site's target.</param>
    /// <param name="returnType">The return type of the call site.</param>
    /// <param name="writeStub">Writes the body of the bootstrap stub.</param>
    IndyCallSiteDefinition<TClrField, TClrMethod> DefineIndyCallSite(TClrType delegateType, TJvmType returnType, Action<TCodeEmitter, IndyCallSiteDefinition<TClrField, TClrMethod>> writeStub);

    /// <summary>
    /// Defines a static method through which the class uses a member that is bound at run time: it calls a method, or reads or
    /// writes a field.
    /// </summary>
    /// <param name="firstArgByRef">Whether the first argument, a ghost, is passed by reference.</param>
    /// <param name="writeBody">Writes the body of the method.</param>
    TClrMethod DefineMethodHandleDispatchStub(TJvmType returnType, TJvmType[] args, bool firstArgByRef, Action<TCodeEmitter> writeBody);

    /// <summary>
    /// Defines a static field for the delegate, of type <paramref name="fieldType"/>, through which a stub uses a member that is
    /// bound at run time.
    /// </summary>
    TClrField DefineMethodHandleInvokeCacheField(TClrType fieldType);

    #endregion

}
