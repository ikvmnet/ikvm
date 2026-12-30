using java.lang.invoke;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// A delegate type can be written in Java, as a final class that extends cli.System.MulticastDelegate and has a nested
/// interface with the method of the delegate. These tests create delegates of such types in the ways Java code can.
/// </summary>
[TestClass]
public class JavaDelegateTests
{

    /// <summary>
    /// Java code can create a delegate with 'new'.
    /// </summary>
    [DataTestMethod]
    [DataRow(DelegateKind.JavaCompiled)]
    [DataRow(DelegateKind.JavaDynamic)]
    public void NewCreatesDelegate(DelegateKind kind)
    {
        var type = new TestDelegateType(kind);
        var c = new TestClassBuilder("DelegateFactory");
        c.AddMethod("create", $"(L{type.InterfaceName};)L{type.Name};", 3, 1, (code, handlers) => code
            .New(c.Class(type.Name))
            .Dup()
            .Aload0()
            .InvokeSpecial(c.Constants.GetOrAddMethodref(type.Name, "<init>", type.ConstructorSignature))
            .Areturn());

        type.ShouldCallTarget(c.Load(type.Loader).GetRuntimeType().GetMethod("create").Invoke(null, [type.Target]));
    }

    /// <summary>
    /// Java code can create a delegate by reflection, with 'Constructor.newInstance'.
    /// </summary>
    [DataTestMethod]
    [DataRow(DelegateKind.JavaCompiled)]
    [DataRow(DelegateKind.JavaDynamic)]
    public void ReflectionCreatesDelegate(DelegateKind kind)
    {
        var type = new TestDelegateType(kind);
        type.ShouldCallTarget(type.DelegateClass.getConstructor(type.InterfaceClass).newInstance(type.Target));
    }

    /// <summary>
    /// The handle is the first use of the type, so the runtime has to recognize a delegate type that it hasn't compiled.
    /// </summary>
    [DataTestMethod]
    [DataRow(DelegateKind.JavaCompiled)]
    [DataRow(DelegateKind.JavaDynamic)]
    public void FindConstructorCreatesDelegate(DelegateKind kind)
    {
        var type = new TestDelegateType(kind);
        var handle = MethodHandles.publicLookup().findConstructor(type.DelegateClass, MethodType.methodType(java.lang.Void.TYPE, type.InterfaceClass));
        type.ShouldCallTarget(handle.invokeWithArguments(type.Target));
    }

    /// <summary>
    /// Java code can create a delegate with the method handle that 'MethodHandles.Lookup.unreflectConstructor' returns
    /// for its constructor.
    /// </summary>
    [DataTestMethod]
    [DataRow(DelegateKind.JavaCompiled)]
    [DataRow(DelegateKind.JavaDynamic)]
    public void UnreflectConstructorCreatesDelegate(DelegateKind kind)
    {
        var type = new TestDelegateType(kind);
        var handle = MethodHandles.publicLookup().unreflectConstructor(type.DelegateClass.getConstructor(type.InterfaceClass));
        type.ShouldCallTarget(handle.invokeWithArguments(type.Target));
    }

}
