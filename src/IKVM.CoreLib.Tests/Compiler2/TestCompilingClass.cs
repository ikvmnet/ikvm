using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Reflection.Metadata;

using IKVM.ByteCode;
using IKVM.CoreLib.Compiler;
using IKVM.CoreLib.Diagnostics;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// The .NET class that the methods of a test become a part of.
/// </summary>
/// <param name="type"></param>
/// <param name="system"></param>
sealed class TestCompilingClass(TypeBuilder type, TestCompilerSystem system) : DiagnosticEventHandler, ICompilingClass<TestJavaType, TestJavaMethod, TestCodeGenerator, Type, FieldInfo, MethodBase>
{

    readonly Dictionary<(Type, int), object> _values = [];
    readonly Dictionary<string, TestCodeGenerator> _stubs = [];
    readonly Dictionary<(string, int), FieldInfo> _constantFields = [];
    readonly List<string> _warnings = [];
    readonly List<(string FieldName, string StubName, Type DelegateType)> _callSites = [];
    int _memberCount;

    /// <summary>
    /// Gets the listings of the methods that the compiler has added to the class.
    /// </summary>
    public IReadOnlyDictionary<string, string[]> Stubs => _stubs.ToDictionary(i => i.Key, i => i.Value.List());

    /// <summary>
    /// Gets what the compiler has told the user of ikvmc.
    /// </summary>
    public IReadOnlyList<string> Warnings => _warnings;

    /// <inheritdoc />
    public IDiagnosticHandler Diagnostics => this;

    /// <inheritdoc />
    public override bool IsEnabled(Diagnostic diagnostic) => true;

    /// <inheritdoc />
    public override void Report(in DiagnosticEvent @event) => _warnings.Add(@event.Diagnostic.Name + ": " + @event.Args[1]);

    #region Values that the class holds

    /// <inheritdoc />
    public void EmitCallerID(TestCodeGenerator il, bool dynamic) => EmitCall(il, nameof(RuntimeMethods.GetCallerID));

    /// <inheritdoc />
    public void EmitHostCallerID(TestCodeGenerator il) => EmitCall(il, nameof(RuntimeMethods.GetHostCallerID));

    /// <inheritdoc />
    public void EmitDynamicClassLiteral(TestCodeGenerator il, TestJavaType type, bool dynamicCallerID)
    {
        il.EmitLdstr(type.Name);
        EmitCall(il, nameof(RuntimeMethods.GetDynamicClass));
    }

    /// <inheritdoc />
    public void EmitLiveObjectLoad(TestCodeGenerator il, object value) => throw new NotSupportedException();

    /// <inheritdoc />
    public FieldInfo GetMethodTypeField(MethodTypeConstantHandle handle) => GetField("methodType", handle.Slot);

    /// <inheritdoc />
    public FieldInfo GetMethodTypeCacheField(MethodTypeConstantHandle handle) => GetField("methodTypeCache", handle.Slot);

    /// <inheritdoc />
    public FieldInfo GetMethodHandleCacheField(MethodHandleConstantHandle handle) => GetField("methodHandleCache", handle.Slot);

    /// <summary>
    /// Writes the call of a method of the runtime.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="name"></param>
    static void EmitCall(TestCodeGenerator il, string name) => il.Emit(ILOpCode.Call, typeof(RuntimeMethods).GetMethod(name)!);

    #endregion

    #region Members that the class gets

    /// <inheritdoc />
    public T GetValue<T>(int key) where T : class, new()
    {
        if (!_values.TryGetValue((typeof(T), key), out var value))
            _values[(typeof(T), key)] = value = new T();

        return (T)value;
    }

    /// <inheritdoc />
    public MethodBase GetInvokeSpecialStub(TestJavaMethod method) => throw new NotSupportedException();

    /// <inheritdoc />
    public bool EmitLambdaMetafactory(TestCodeGenerator il, InvokeDynamicConstantHandle handle)
    {
        if (!system.Settings.CreatesLambdas)
            return false;

        il.Emit(ILOpCode.Newobj, typeof(Box).GetConstructor([])!);
        return true;
    }

    /// <inheritdoc />
    public IndyCallSiteDefinition<FieldInfo, MethodBase> DefineIndyCallSite(Type delegateType, TestJavaType returnType, Action<TestCodeGenerator, IndyCallSiteDefinition<FieldInfo, MethodBase>> writeStub)
    {
        var parameterTypes = system.GetDelegateInvokeMethod(delegateType).GetParameters().Select(i => i.ParameterType).ToArray();
        var definition = new IndyCallSiteDefinition<FieldInfo, MethodBase>(DefineField("callSite", delegateType), typeof(RuntimeMethods).GetMethod(nameof(RuntimeMethods.GetTarget))!.MakeGenericMethod(delegateType), parameterTypes.Length);
        var stub = DefineStub("bootstrap", system.TypeAsSignatureType(returnType), parameterTypes, il => writeStub(il, definition));
        _callSites.Add((definition.Field.Name, stub.Name, delegateType));
        return definition;
    }

    /// <summary>
    /// Lets each call site call its bootstrap stub at first. In the runtime, the static constructor of the class does that.
    /// </summary>
    /// <param name="createdType">The finished class.</param>
    public void InitializeCallSites(Type createdType)
    {
        foreach (var (fieldName, stubName, delegateType) in _callSites)
            createdType.GetField(fieldName)!.SetValue(null, createdType.GetMethod(stubName)!.CreateDelegate(delegateType));
    }

    /// <inheritdoc />
    public MethodBase DefineMethodHandleDispatchStub(TestJavaType returnType, TestJavaType[] args, bool firstArgByRef, Action<TestCodeGenerator> writeBody)
    {
        var parameterTypes = args.Select(i => system.TypeAsSignatureType(i)).ToArray();
        if (firstArgByRef)
            parameterTypes[0] = parameterTypes[0].MakeByRefType();

        return DefineStub("stub", system.TypeAsSignatureType(returnType), parameterTypes, writeBody);
    }

    /// <inheritdoc />
    public FieldInfo DefineMethodHandleInvokeCacheField(Type fieldType) => DefineField("target", fieldType);

    /// <summary>
    /// Defines a static method that only throws an exception.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="returnType"></param>
    /// <param name="parameterTypes"></param>
    /// <returns></returns>
    public MethodBuilder DefineMethod(string name, Type returnType, Type[] parameterTypes)
    {
        var method = type.DefineMethod(name, MethodAttributes.Public | MethodAttributes.Static, returnType, parameterTypes);
        method.GetILGenerator().Emit(OpCodes.Ldnull);
        method.GetILGenerator().Emit(OpCodes.Throw);
        return method;
    }

    /// <summary>
    /// Defines a static method, and keeps its listing.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="returnType"></param>
    /// <param name="parameterTypes"></param>
    /// <param name="writeBody"></param>
    /// <returns></returns>
    MethodBuilder DefineStub(string name, Type returnType, Type[] parameterTypes, Action<TestCodeGenerator> writeBody)
    {
        var method = type.DefineMethod(GetUniqueName(name), MethodAttributes.Public | MethodAttributes.Static, returnType, parameterTypes);
        var il = _stubs[method.Name] = new TestCodeGenerator(method.GetILGenerator());
        writeBody(il);
        return method;
    }

    /// <summary>
    /// Gets the static field for a constant.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    FieldInfo GetField(string name, int constantIndex)
    {
        if (!_constantFields.TryGetValue((name, constantIndex), out var field))
            _constantFields.Add((name, constantIndex), field = DefineField(name, typeof(object)));

        return field;
    }

    /// <summary>
    /// Defines a static field.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="fieldType"></param>
    /// <returns></returns>
    FieldBuilder DefineField(string name, Type fieldType) => type.DefineField(GetUniqueName(name), fieldType, FieldAttributes.Public | FieldAttributes.Static);

    /// <summary>
    /// Gets a name that no other member has: the first one gets no number.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    string GetUniqueName(string name) => _memberCount++ == 0 ? name : name + _memberCount;

    #endregion

}
