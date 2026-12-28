using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Diagnostics;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// The .NET class that the methods of a test become a part of.
/// </summary>
/// <param name="type"></param>
sealed class TestCompilingClass(TypeBuilder type) : DiagnosticEventHandler
{

    readonly Dictionary<string, TestCodeGenerator> _stubs = [];
    readonly List<TestCodeGenerator> _unfinishedMethods = [];
    readonly List<string> _callSiteInitializers = [];
    readonly Dictionary<(string, int), FieldInfo> _constantFields = [];
    readonly List<string> _warnings = [];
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
    public override bool IsEnabled(Diagnostic diagnostic) => true;

    /// <inheritdoc />
    public override void Report(in DiagnosticEvent @event) => _warnings.Add(@event.Diagnostic.Name + ": " + @event.Args[1]);

    /// <summary>
    /// Creates the .NET class.
    /// </summary>
    /// <returns></returns>
    public Type CreateType()
    {
        if (_unfinishedMethods.Count > 0)
            throw new InvalidOperationException("The compiler hasn't finished a method that it has added.");

        // in the runtime, each call site has a class with a static constructor
        var createdType = type.CreateType()!;
        foreach (var initializer in _callSiteInitializers)
            createdType.GetMethod(initializer)!.Invoke(null, null);

        return createdType;
    }

    #region Methods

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
    /// Defines a static method for the compiler, and keeps its listing.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="returnType"></param>
    /// <param name="parameterTypes"></param>
    /// <param name="il"></param>
    /// <returns></returns>
    public MethodBuilder DefineStub(string name, Type returnType, Type[] parameterTypes, out TestCodeGenerator il) => DefineCompiledMethod(GetUniqueName(name), returnType, parameterTypes, out il);

    /// <summary>
    /// Defines the members of a call site. The field contains the delegate that the call site calls.
    /// </summary>
    /// <param name="delegateType"></param>
    /// <param name="returnType"></param>
    /// <returns></returns>
    public CallSiteDefinition<TestCodeGenerator, FieldInfo, MethodBase> DefineCallSite(Type delegateType, Type returnType)
    {
        var parameterTypes = delegateType.GetMethod("Invoke")!.GetParameters().Select(i => i.ParameterType).ToArray();
        var field = DefineField("callSite", delegateType);
        var stub = DefineStub("bootstrap", returnType, parameterTypes, out var stubGenerator);
        var initializer = DefineCompiledMethod(field.Name + "Initializer", typeof(void), [], out var initializerGenerator);
        _callSiteInitializers.Add(initializer.Name);
        return new(field, GetMethod(nameof(RuntimeMethods.GetTarget), delegateType), GetMethod(nameof(RuntimeMethods.CreateCallSite), delegateType), stub, parameterTypes.Length, stubGenerator, initializerGenerator);
    }

    /// <summary>
    /// Says that the code of a method is complete.
    /// </summary>
    /// <param name="il"></param>
    public void FinishMethod(TestCodeGenerator il)
    {
        if (!_unfinishedMethods.Remove(il))
            throw new InvalidOperationException("The method has already been finished.");
    }

    /// <summary>
    /// Defines a static method, and keeps its listing.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="returnType"></param>
    /// <param name="parameterTypes"></param>
    /// <param name="il"></param>
    /// <returns></returns>
    MethodBuilder DefineCompiledMethod(string name, Type returnType, Type[] parameterTypes, out TestCodeGenerator il)
    {
        var method = type.DefineMethod(name, MethodAttributes.Public | MethodAttributes.Static, returnType, parameterTypes);
        il = _stubs[method.Name] = new TestCodeGenerator(method.GetILGenerator());
        _unfinishedMethods.Add(il);
        return method;
    }

    /// <summary>
    /// Gets a generic method of the runtime.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="typeArgument"></param>
    /// <returns></returns>
    static MethodInfo GetMethod(string name, Type typeArgument) => typeof(RuntimeMethods).GetMethod(name)!.MakeGenericMethod(typeArgument);

    #endregion

    #region Fields

    /// <summary>
    /// Gets the static field for a constant.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="constantIndex"></param>
    /// <returns></returns>
    public FieldInfo GetField(string name, int constantIndex)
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
    public FieldBuilder DefineField(string name, Type fieldType) => type.DefineField(GetUniqueName(name), fieldType, FieldAttributes.Public | FieldAttributes.Static);

    /// <summary>
    /// Gets a name that no other member has: the first one gets no number.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    string GetUniqueName(string name) => _memberCount++ == 0 ? name : name + _memberCount;

    #endregion

}
