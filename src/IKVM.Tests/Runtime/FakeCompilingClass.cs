using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Linking;
using IKVM.Runtime;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The class that a test compiles a method for with <see cref="FakeCompilerSystem"/>.
/// </summary>
/// <remarks>
/// No test compiles code yet that needs anything outside of its method, so every member throws
/// <see cref="NotSupportedException"/> with its name, which shows what to add.
/// </remarks>
sealed class FakeCompilingClass : ICompilingClass<TestJavaType, TestJavaMethod>
{

    /// <summary>
    /// Gets the exception for a member that the class does not support yet.
    /// </summary>
    /// <param name="member">The name of the member, by default that of the caller.</param>
    static NotSupportedException Unsupported([CallerMemberName] string member = null) => new($"The fake class does not support {member} yet.");

    #region Values that the class holds

    /// <inheritdoc />
    public void EmitCallerID(CodeEmitter il, bool dynamic) => throw Unsupported();

    /// <inheritdoc />
    public void EmitHostCallerID(CodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitDynamicClassLiteral(CodeEmitter il, TestJavaType type, bool dynamicCallerID) => throw Unsupported();

    /// <inheritdoc />
    public void EmitLiveObjectLoad(CodeEmitter il, object value) => throw Unsupported();

    #endregion

    #region Helper types, stubs and fields

    /// <inheritdoc />
    public T GetValue<T>(int key) where T : class, new() => throw Unsupported();

    /// <inheritdoc />
    public MethodInfo GetInvokeSpecialStub(TestJavaMethod method) => throw Unsupported();

    /// <inheritdoc />
    public bool EmitLambdaMetafactory(CodeEmitter il, InvokeDynamicConstantHandle handle) => throw Unsupported();

    /// <inheritdoc />
    public TypeBuilder DefineIndyCallSiteType() => throw Unsupported();

    /// <inheritdoc />
    public TypeBuilder DefineMethodTypeConstantType(MethodTypeConstantHandle handle) => throw Unsupported();

    /// <inheritdoc />
    public MethodBuilder DefineMethodHandleDispatchStub(Type returnType, Type[] parameterTypes) => throw Unsupported();

    /// <inheritdoc />
    public FieldBuilder DefineMethodHandleInvokeCacheField(Type fieldType) => throw Unsupported();

    /// <inheritdoc />
    public FieldBuilder DefineDynamicMethodHandleCacheField() => throw Unsupported();

    /// <inheritdoc />
    public FieldBuilder DefineDynamicMethodTypeCacheField() => throw Unsupported();

    #endregion

}
