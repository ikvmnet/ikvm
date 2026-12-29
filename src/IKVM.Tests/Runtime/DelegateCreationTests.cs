using System;
using System.Reflection;

using FluentAssertions;

using IKVM.ByteCode;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Creates delegates in Java code from objects that implement the nested <c>Method</c> interface of the delegate type.
/// The class of such an object can lack an <c>Invoke</c> method that the delegate can call: javac rejects such a class,
/// but the JVM loads it, and only a call of the method fails. So creating the delegate has to work, and invoking it has
/// to throw the error of that call.
/// </summary>
[TestClass]
public class DelegateCreationTests
{

    const string DelegateName = "cli/System/Action";
    const string InterfaceName = "cli/System/Action$Method";
    const string TargetName = "DelegateTarget";

    /// <summary>
    /// Creates an object of a class that implements the interface of the delegate. The class has an <c>Invoke</c> method
    /// with the given access flags, or none.
    /// </summary>
    static object CreateTarget(ByteArrayClassLoader loader, AccessFlag? invokeFlags)
    {
        var c = new TestClassBuilder(TargetName, InterfaceName);
        c.AddDefaultConstructor();
        c.AddField(AccessFlag.Public, "invoked", "Z");
        if (invokeFlags is AccessFlag flags)
        {
            if ((flags & AccessFlag.Static) != 0)
                c.AddMethod(flags, "Invoke", "()V", 0, 0, (code, handlers) => code.Return());
            else
                c.AddMethod(flags, "Invoke", "()V", 2, 1, (code, handlers) => code
                    .Aload0()
                    .Iconst1()
                    .PutField(c.Constants.GetOrAddFieldref(TargetName, "invoked", "Z"))
                    .Return());
        }

        return Activator.CreateInstance(c.Load(loader).GetRuntimeType());
    }

    /// <summary>
    /// Creates a delegate with <c>new cli.System.Action(target)</c>, where the target is a parameter of the given type.
    /// If that is the interface, the class of the target is only known at run time, and
    /// <c>ByteCodeHelper.DynamicCreateDelegate</c> looks for the method. If it is the class of the target, the compiler
    /// does.
    /// </summary>
    static Action CreateDelegate(ByteArrayClassLoader loader, string parameterType, object target)
    {
        var c = new TestClassBuilder("DelegateFactory");
        c.AddMethod("create", $"(L{parameterType};)L{DelegateName};", 3, 1, (code, handlers) => code
            .New(c.Class(DelegateName))
            .Dup()
            .Aload0()
            .InvokeSpecial(c.Constants.GetOrAddMethodref(DelegateName, "<init>", $"(L{InterfaceName};)V"))
            .Areturn());

        try
        {
            return (Action)c.Load(loader).GetRuntimeType().GetMethod("create").Invoke(null, [target]);
        }
        catch (TargetInvocationException e)
        {
            throw e.InnerException;
        }
    }

    [DataTestMethod]
    [DataRow(InterfaceName)]
    [DataRow(TargetName)]
    public void DelegateCallsPublicInvoke(string parameterType)
    {
        var loader = new ByteArrayClassLoader();
        var target = CreateTarget(loader, AccessFlag.Public);
        var action = CreateDelegate(loader, parameterType, target);

        action();
        target.GetType().GetField("invoked").GetValue(target).Should().Be(true);
    }

    /// <summary>
    /// A static method doesn't implement the method of the interface. A class without any <c>Invoke</c> method gets a
    /// public one from the compiler, which throws the same error.
    /// </summary>
    [DataTestMethod]
    [DataRow(InterfaceName, null)]
    [DataRow(InterfaceName, AccessFlag.Public | AccessFlag.Static)]
    [DataRow(TargetName, null)]
    [DataRow(TargetName, AccessFlag.Public | AccessFlag.Static)]
    public void DelegateThrowsAbstractMethodErrorWithoutInstanceInvoke(string parameterType, AccessFlag? invokeFlags)
    {
        var loader = new ByteArrayClassLoader();
        var action = CreateDelegate(loader, parameterType, CreateTarget(loader, invokeFlags));

        action.Should().ThrowExactly<java.lang.AbstractMethodError>().Which.getMessage().Should().Be("DelegateTarget.Invoke()V");
    }

    [DataTestMethod]
    [DataRow(InterfaceName, (AccessFlag)0)]
    [DataRow(InterfaceName, AccessFlag.Protected)]
    [DataRow(InterfaceName, AccessFlag.Private)]
    [DataRow(TargetName, (AccessFlag)0)]
    [DataRow(TargetName, AccessFlag.Protected)]
    [DataRow(TargetName, AccessFlag.Private)]
    public void DelegateThrowsIllegalAccessErrorForNonPublicInvoke(string parameterType, AccessFlag invokeFlags)
    {
        var loader = new ByteArrayClassLoader();
        var action = CreateDelegate(loader, parameterType, CreateTarget(loader, invokeFlags));

        action.Should().ThrowExactly<java.lang.IllegalAccessError>().Which.getMessage().Should().Be("DelegateTarget.Invoke()V");
    }

}
