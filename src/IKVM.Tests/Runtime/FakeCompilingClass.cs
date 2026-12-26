using System;
using System.Reflection;
using System.Runtime.CompilerServices;

using IKVM.ByteCode;
using IKVM.CoreLib.Compiler;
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
sealed class FakeCompilingClass : ICompilingClass<TestJavaType, TestJavaMethod, CodeEmitter, Type, FieldInfo, MethodBase>
{

    static NotSupportedException Unsupported([CallerMemberName] string member = null) => new($"The fake class does not support {member} yet.");

    #region Values that the class holds

    public void EmitCallerID(CodeEmitter il, bool dynamic) => throw Unsupported();

    public void EmitHostCallerID(CodeEmitter il) => throw Unsupported();

    public void EmitDynamicClassLiteral(CodeEmitter il, TestJavaType type, bool dynamicCallerID) => throw Unsupported();

    public void EmitLiveObjectLoad(CodeEmitter il, object value) => throw Unsupported();

    public FieldInfo GetMethodTypeField(MethodTypeConstantHandle handle) => throw Unsupported();

    public FieldInfo GetMethodTypeCacheField(MethodTypeConstantHandle handle) => throw Unsupported();

    public FieldInfo GetMethodHandleCacheField(MethodHandleConstantHandle handle) => throw Unsupported();

    #endregion

    #region Helper types and stubs

    public T GetValue<T>(int key) where T : class, new() => throw Unsupported();

    public MethodBase GetInvokeSpecialStub(TestJavaMethod method) => throw Unsupported();

    public bool EmitLambdaMetafactory(CodeEmitter il, InvokeDynamicConstantHandle handle) => throw Unsupported();

    public IndyCallSiteDefinition<FieldInfo, MethodBase> DefineIndyCallSite(Type delegateType, TestJavaType returnType, Action<CodeEmitter, IndyCallSiteDefinition<FieldInfo, MethodBase>> writeStub) => throw Unsupported();

    public MethodBase DefineMethodHandleDispatchStub(TestJavaType returnType, TestJavaType[] args, bool firstArgByRef, Action<CodeEmitter> writeBody) => throw Unsupported();

    public FieldInfo DefineMethodHandleInvokeCacheField(Type fieldType) => throw Unsupported();

    #endregion

}
