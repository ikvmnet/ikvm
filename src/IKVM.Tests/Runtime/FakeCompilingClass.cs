using System;
using System.Runtime.CompilerServices;

using IKVM.ByteCode;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Diagnostics;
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

    static NotSupportedException Unsupported([CallerMemberName] string member = null) => new($"The fake class does not support {member} yet.");

    public IDiagnosticHandler Diagnostics => throw Unsupported();

    #region Values that the class holds

    public void EmitCallerID(FakeCodeEmitter il, bool dynamic) => throw Unsupported();

    public void EmitHostCallerID(FakeCodeEmitter il) => throw Unsupported();

    public void EmitDynamicClassLiteral(FakeCodeEmitter il, TestJavaType type, bool dynamicCallerID) => throw Unsupported();

    public void EmitLiveObjectLoad(FakeCodeEmitter il, object value) => throw Unsupported();

    public FakeClrField GetMethodTypeField(MethodTypeConstantHandle handle) => throw Unsupported();

    public FakeClrField GetMethodTypeCacheField(MethodTypeConstantHandle handle) => throw Unsupported();

    public FakeClrField GetMethodHandleCacheField(MethodHandleConstantHandle handle) => throw Unsupported();

    #endregion

    #region Helper types and stubs

    public T GetValue<T>(int key) where T : class, new() => throw Unsupported();

    public FakeClrMethod GetInvokeSpecialStub(TestJavaMethod method) => throw Unsupported();

    public bool EmitLambdaMetafactory(FakeCodeEmitter il, InvokeDynamicConstantHandle handle) => throw Unsupported();

    public IndyCallSiteDefinition<FakeClrField, FakeClrMethod> DefineIndyCallSite(FakeClrType delegateType, TestJavaType returnType, Action<FakeCodeEmitter, IndyCallSiteDefinition<FakeClrField, FakeClrMethod>> writeStub) => throw Unsupported();

    public FakeClrMethod DefineMethodHandleDispatchStub(TestJavaType returnType, TestJavaType[] args, bool firstArgByRef, Action<FakeCodeEmitter> writeBody) => throw Unsupported();

    public FakeClrField DefineMethodHandleInvokeCacheField(FakeClrType fieldType) => throw Unsupported();

    #endregion

}
