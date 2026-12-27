using System;
using System.Runtime.CompilerServices;

using IKVM.ByteCode;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The class that a test compiles a method for with <see cref="FakeCompilerSystem"/>.
/// </summary>
/// <remarks>
/// No test compiles code yet that needs anything outside of its method, so every member throws
/// <see cref="NotSupportedException"/> with its name, which shows what to add.
/// </remarks>
sealed class FakeCompilingClass : ICompilingClass<TestJavaType, TestJavaMethod, FakeCodeEmitter, FakeClrType, FakeClrField, FakeClrMethod>
{

    /// <summary>
    /// Gets the exception for a member that the class does not support yet.
    /// </summary>
    /// <param name="member">The name of the member, by default that of the caller.</param>
    static NotSupportedException Unsupported([CallerMemberName] string member = null) => new($"The fake class does not support {member} yet.");

    #region Values that the class holds

    /// <inheritdoc />
    public void EmitCallerID(FakeCodeEmitter il, bool dynamic) => throw Unsupported();

    /// <inheritdoc />
    public void EmitHostCallerID(FakeCodeEmitter il) => throw Unsupported();

    /// <inheritdoc />
    public void EmitDynamicClassLiteral(FakeCodeEmitter il, TestJavaType type, bool dynamicCallerID) => throw Unsupported();

    /// <inheritdoc />
    public void EmitLiveObjectLoad(FakeCodeEmitter il, object value) => throw Unsupported();

    /// <inheritdoc />
    public FakeClrField GetMethodTypeField(MethodTypeConstantHandle handle) => throw Unsupported();

    /// <inheritdoc />
    public FakeClrField GetMethodTypeCacheField(MethodTypeConstantHandle handle) => throw Unsupported();

    /// <inheritdoc />
    public FakeClrField GetMethodHandleCacheField(MethodHandleConstantHandle handle) => throw Unsupported();

    #endregion

    #region Helper types and stubs

    /// <inheritdoc />
    public T GetValue<T>(int key) where T : class, new() => throw Unsupported();

    /// <inheritdoc />
    public FakeClrMethod GetInvokeSpecialStub(TestJavaMethod method) => throw Unsupported();

    /// <inheritdoc />
    public bool EmitLambdaMetafactory(FakeCodeEmitter il, InvokeDynamicConstantHandle handle) => throw Unsupported();

    /// <inheritdoc />
    public IndyCallSiteDefinition<FakeClrField, FakeClrMethod> DefineIndyCallSite(FakeClrType delegateType, TestJavaType returnType, Action<FakeCodeEmitter, IndyCallSiteDefinition<FakeClrField, FakeClrMethod>> writeStub) => throw Unsupported();

    /// <inheritdoc />
    public FakeClrMethod DefineMethodHandleDispatchStub(TestJavaType returnType, TestJavaType[] args, bool firstArgByRef, Action<FakeCodeEmitter> writeBody) => throw Unsupported();

    /// <inheritdoc />
    public FakeClrField DefineMethodHandleInvokeCacheField(FakeClrType fieldType) => throw Unsupported();

    #endregion

}
