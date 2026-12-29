using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;

using java.lang.invoke;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Java code creates a .NET delegate from an object that implements the nested <c>Method</c> interface of the delegate
/// type. These tests call that constructor through method handles. The handle for another constructor allocates the
/// object first and then calls the constructor on it, but .NET doesn't allow that for a delegate.
/// </summary>
[TestClass]
public class DelegateConstructorHandleTests
{

    static readonly java.lang.Class ActionClass = java.lang.Class.forName("cli.System.Action");
    static readonly java.lang.Class ActionInterface = java.lang.Class.forName("cli.System.Action$Method");

    /// <summary>
    /// Creates an object of a class that implements the given interface of a delegate type and counts the calls of its
    /// <c>Invoke</c> method.
    /// </summary>
    static object CreateTarget(string interfaceName, string invokeSignature, ushort invokeLocals, Action<CodeBuilder> emitReturn)
    {
        var c = new TestClassBuilder("DelegateTarget", interfaceName);
        c.AddDefaultConstructor();
        c.AddField(AccessFlag.Public, "calls", "I");
        c.AddMethod(AccessFlag.Public, "Invoke", invokeSignature, 3, invokeLocals, (code, handlers) =>
        {
            var calls = c.Constants.GetOrAddFieldref("DelegateTarget", "calls", "I");
            code.Aload0().Dup().GetField(calls).Iconst1().Iadd().PutField(calls);
            emitReturn(code);
        });

        return Activator.CreateInstance(c.Load().GetRuntimeType());
    }

    static int GetCalls(object target)
    {
        return (int)target.GetType().GetField("calls").GetValue(target);
    }

    /// <summary>
    /// Checks that the function creates an <see cref="Action"/> that calls the object it was created from.
    /// </summary>
    static void AssertCreatesAction(Func<object, object> create)
    {
        var target = CreateTarget("cli/System/Action$Method", "()V", 1, code => code.Return());
        var action = create(target).Should().BeOfType<Action>().Subject;
        action.Target.Should().BeSameAs(target);

        action();
        GetCalls(target).Should().Be(1);
    }

    [TestMethod]
    public void FindConstructorCreatesDelegate()
    {
        var handle = MethodHandles.publicLookup().findConstructor(ActionClass, MethodType.methodType(java.lang.Void.TYPE, ActionInterface));
        AssertCreatesAction(target => handle.invokeWithArguments(target));
    }

    [TestMethod]
    public void UnreflectConstructorCreatesDelegate()
    {
        var handle = MethodHandles.publicLookup().unreflectConstructor(ActionClass.getConstructor(ActionInterface));
        AssertCreatesAction(target => handle.invokeWithArguments(target));
    }

    [TestMethod]
    public void GetDelegateFromMethodCreatesDelegate()
    {
        var create = (Func<object, object>)global::ikvm.runtime.Util.getDelegateFromMethod(typeof(Func<object, object>), ActionClass.getConstructor(ActionInterface));
        AssertCreatesAction(create);
    }

    /// <summary>
    /// The handle is a constant in the class file, as it is when javac compiles a constructor reference.
    /// </summary>
    [TestMethod]
    public void ConstantHandleCreatesDelegate()
    {
        var c = new TestClassBuilder("DelegateFactory", AccessFlag.Public, 51);
        c.AddMethod("create", "(Lcli/System/Action$Method;)Lcli/System/Action;", 2, 1, (code, handlers) => code
            .LoadConstant(c.Constants.GetOrAddMethodHandle(MethodHandleKind.NewInvokeSpecial, c.Constants.GetOrAddMethodref("cli/System/Action", "<init>", "(Lcli/System/Action$Method;)V")))
            .Aload0()
            .InvokeVirtual(c.Constants.GetOrAddMethodref("java/lang/invoke/MethodHandle", "invokeExact", "(Lcli/System/Action$Method;)Lcli/System/Action;"))
            .Areturn());

        var create = c.Load().GetRuntimeType().GetMethod("create");
        AssertCreatesAction(target => create.Invoke(null, [target]));
    }

    [TestMethod]
    public void CreatesDelegateWithParametersAndResult()
    {
        var target = CreateTarget("cli/System/Reflection/TypeFilter$Method", "(Lcli/System/Type;Ljava/lang/Object;)Z", 3, code => code.Iconst1().Ireturn());
        var handle = MethodHandles.publicLookup().findConstructor(
            java.lang.Class.forName("cli.System.Reflection.TypeFilter"),
            MethodType.methodType(java.lang.Void.TYPE, java.lang.Class.forName("cli.System.Reflection.TypeFilter$Method")));

        var filter = (System.Reflection.TypeFilter)handle.invokeWithArguments(target);
        filter(typeof(string), "x").Should().BeTrue();
        GetCalls(target).Should().Be(1);
    }

}
