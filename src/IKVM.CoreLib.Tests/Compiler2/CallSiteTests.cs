using System;
using System.Collections.Generic;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Dynamic call sites. The first call executes a bootstrap method, which is called like <c>MethodHandle.invoke</c>.
/// </summary>
[TestClass]
public class CallSiteTests : CompilerTestBase
{

    /// <summary>
    /// The descriptor of a bootstrap method without constants, up to the type of the result.
    /// </summary>
    const string PlainParameters = "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;)";

    /// <summary>
    /// The descriptor of a bootstrap method without constants.
    /// </summary>
    const string PlainDescriptor = PlainParameters + "Ljava/lang/invoke/CallSite;";

    /// <summary>
    /// Compiles a method that takes an int and returns the result of a dynamic call site for <see cref="Lib.get"/>.
    /// </summary>
    /// <param name="getBootstrapMethod"></param>
    /// <param name="getArguments">Returns the arguments of the bootstrap method that are constants.</param>
    /// <returns></returns>
    CompiledMethod CompileCallSite(Func<MethodHandleConstantHandle> getBootstrapMethod, Func<ConstantHandle[]>? getArguments = null)
    {
        Version = ClassFormatVersion.Java8;
        return Compile("(I)I", code => code.Iload0().InvokeDynamic(CallSite("get", "(I)I", getBootstrapMethod(), getArguments?.Invoke() ?? []), 0, 0).Ireturn());
    }

    /// <summary>
    /// Gets the instructions with which a bootstrap stub calls its bootstrap method.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    static IEnumerable<string> GetBootstrapCall(CompiledMethod method) => method.Stubs["bootstrap2"].Skip(1).TakeWhile(i => !i.StartsWith("leave"));

    /// <summary>
    /// The first call executes the bootstrap method and stores what it returns. All others call that directly.
    /// </summary>
    [TestMethod]
    public void BootstrapMethodIsCalledOnce()
    {
        var function = CompileCallSite(() => StaticMethodHandle("Bootstrap", "many", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;Ljava/lang/String;[Ljava/lang/Object;)Ljava/lang/invoke/CallSite;"), () => [String("bootstrap")]).CreateDelegate<Func<int, int>>();

        function(5).Should().Be(5);
        function(6).Should().Be(6);
        Lib.Said.Should().Equal("bootstrap");
    }

    /// <summary>
    /// A constant is converted to the type of its parameter if that contains all values of its own type, as in a call of
    /// <c>MethodHandle.invoke</c>.
    /// </summary>
    [TestMethod]
    public void NumbersAreConverted()
    {
        var method = CompileCallSite(
            () => StaticMethodHandle("Bootstrap", "numbers", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;IJD)Ljava/lang/invoke/CallSite;"),
            () => [Int(1), Int(2), Float(3)]);

        GetBootstrapCall(method).Should().Equal(
            "call GetCallerID", "call MethodHandles.lookup", "ldstr \"get\"", "call LoadMethodType<Func<Int32, Int32>>",
            "ldc.i4 1",
            "ldc.i4 2", "conv.i8",
            "ldc.r4 3", "conv.r8",
            "call Bootstrap.numbers", "isinst CallSite", "stloc 0");
        method.CreateDelegate<Func<int, int>>()(5).Should().Be(5);
        Lib.Said.Should().Equal("1 2 3");
    }

    /// <summary>
    /// If the last parameter is an array, it gets all arguments that have no parameter of their own. A number becomes an object.
    /// </summary>
    [TestMethod]
    public void RestOfArgumentsIsInArray()
    {
        var method = CompileCallSite(
            () => StaticMethodHandle("Bootstrap", "many", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;Ljava/lang/String;[Ljava/lang/Object;)Ljava/lang/invoke/CallSite;"),
            () => [String("text"), Int(1), String("other")]);

        method.CreateDelegate<Func<int, int>>()(5).Should().Be(5);
        Lib.Said.Should().Equal("text 1 other");
    }

    /// <summary>
    /// The array can contain everything, also what every bootstrap method gets.
    /// </summary>
    [TestMethod]
    public void AllArgumentsAreInArray()
    {
        var method = CompileCallSite(() => StaticMethodHandle("Bootstrap", "all", "([Ljava/lang/Object;)Ljava/lang/invoke/CallSite;"));

        GetBootstrapCall(method).Should().Equal(
            "ldc.i4 3", "newarr Object",
            "dup", "ldc.i4 0", "call GetCallerID", "call MethodHandles.lookup", "stelem Object",
            "dup", "ldc.i4 1", "ldstr \"get\"", "stelem Object",
            "dup", "ldc.i4 2", "call LoadMethodType<Func<Int32, Int32>>", "stelem Object",
            "call Bootstrap.all", "isinst CallSite", "stloc 0");
        method.CreateDelegate<Func<int, int>>()(5).Should().Be(5);
    }

    /// <summary>
    /// The array is one of a ghost interface. For .NET it is only an array of objects, so it gets a tag that says what it is for Java.
    /// </summary>
    [TestMethod]
    public void ArgumentsAreInArrayOfGhostInterface()
    {
        var method = CompileCallSite(
            () => StaticMethodHandle("Bootstrap", "texts", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;[Ljava/lang/CharSequence;)Ljava/lang/invoke/CallSite;"),
            () => [String("text")]);

        GetBootstrapCall(method).Should().ContainInOrder("ldc.i4 1", "ldtoken CharSequence[]", "call AnewarrayGhost<Object>", "dup", "ldc.i4 0", "ldstr \"text\"", "stelem Object", "call Bootstrap.texts");
    }

    /// <summary>
    /// The result of the bootstrap method can't be a call site, because it is no object.
    /// </summary>
    [TestMethod]
    public void ResultThatIsNoObject()
    {
        GetBootstrapCall(CompileCallSite(() => StaticMethodHandle("Bootstrap", "nothing", PlainParameters + "V")))
            .Should().EndWith(["call Bootstrap.nothing", "ldnull", "isinst CallSite", "stloc 0"]);
        GetBootstrapCall(CompileCallSite(() => StaticMethodHandle("Bootstrap", "number", PlainParameters + "I")))
            .Should().EndWith(["call Bootstrap.number", "pop", "ldnull", "isinst CallSite", "stloc 0"]);
    }

    /// <summary>
    /// The result is of a ghost interface, which has another form in signatures.
    /// </summary>
    [TestMethod]
    public void ResultOfGhostInterface()
    {
        GetBootstrapCall(CompileCallSite(() => StaticMethodHandle("Bootstrap", "text", PlainParameters + "Ljava/lang/CharSequence;")))
            .Should().EndWith(["call Bootstrap.text", "call CharSequence.GetObject", "isinst CallSite", "stloc 0"]);
    }

    /// <summary>
    /// A constructor of a call site can be the bootstrap method as well.
    /// </summary>
    [TestMethod]
    public void ConstructorAsBootstrapMethod()
    {
        var method = CompileCallSite(() => Constants.GetOrAddMethodHandle(MethodHandleKind.NewInvokeSpecial, Method("NamedCallSite", "<init>", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;)V")));

        GetBootstrapCall(method).Should().Contain("newobj NamedCallSite");
        method.CreateDelegate<Func<int, int>>()(5).Should().Be(5);
    }

    /// <summary>
    /// There are fewer or more constants than parameters.
    /// </summary>
    [TestMethod]
    public void WrongNumberOfArguments()
    {
        foreach (var method in new[]
        {
            CompileCallSite(() => StaticMethodHandle("Bootstrap", "plain", PlainDescriptor), () => [Int(1)]),
            CompileCallSite(() => StaticMethodHandle("Bootstrap", "small", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;S)Ljava/lang/invoke/CallSite;")),
        })
            method.Invoking(m => m.CreateDelegate<Func<int, int>>()(5)).Should().Throw<JavaError>().WithMessage("java.lang.invoke.WrongMethodTypeException");
    }

    /// <summary>
    /// An array only takes several constants if the method is declared with a variable number of arguments.
    /// </summary>
    [TestMethod]
    public void ArrayWithoutVariableNumberOfArguments()
    {
        foreach (var count in new[] { 0, 1, 2 })
            CompileCallSite(
                () => StaticMethodHandle("Bootstrap", "array", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;[Ljava/lang/Object;)Ljava/lang/invoke/CallSite;"),
                () => Enumerable.Repeat<ConstantHandle>(String("text"), count).ToArray())
                .Invoking(m => m.CreateDelegate<Func<int, int>>()(5)).Should().Throw<Exception>();
    }

    /// <summary>
    /// The runtime creates the array of a missing class, if it finds that class. If the method itself is missing, too, only its signature says something
    /// about it.
    /// </summary>
    [TestMethod]
    public void ArrayOfClassThatCannotBeLoaded()
    {
        var method = CompileCallSite(
            () => StaticMethodHandle("Lost", "array", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;[LLost;)Ljava/lang/invoke/CallSite;"),
            () => [String("text")]);

        GetBootstrapCall(method).Should().ContainInOrder("call DynamicLoadMethodHandle", "pop", "ldc.i4 1", "ldstr \"Lost\"", "call GetDynamicClass", "call DynamicNewarray", "ldstr \"text\"", "dup", "ldstr \"Lost\"", "call GetDynamicClass", "call DynamicCast", "stelem Object");
    }

    /// <summary>
    /// A fault handler is copied after every try block that it belongs to, but an instruction in it still has one call site, so that its bootstrap
    /// method is only called once.
    /// </summary>
    [TestMethod]
    public void CopiesOfHandlerShareCallSite()
    {
        Version = ClassFormatVersion.Java8;
        var method = Compile("()V", (code, method) =>
        {
            var first = code.DefineLabel();
            var firstEnd = code.DefineLabel();
            var second = code.DefineLabel();
            var secondEnd = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(first);
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(firstEnd);
            code.InvokeStatic(Method("Lib", "two", "()V"));
            code.MarkLabel(second);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(secondEnd);
            code.Return();
            code.MarkLabel(handler);
            method.Frame([], "java/lang/Throwable");
            code.Astore0();
            code.InvokeDynamic(CallSite("work", "()V", StaticMethodHandle("Bootstrap", "plain", PlainDescriptor)), 0, 0);
            code.Aload0().Athrow();
            method.Catch(first, firstEnd, handler);
            method.Catch(second, secondEnd, handler);
        });

        method.Cil.Count(i => i == "fault").Should().Be(2);
        method.Cil.Count(i => i == "ldsfld callSite").Should().Be(2);
        method.Stubs.Keys.Should().Equal("bootstrap2", "callSiteInitializer");
        method.Invoking(m => m.CreateDelegate<Action>()()).Should().Throw<Failure>();
        Lib.Said.Should().Equal("one", "two", "work");
    }

    /// <summary>
    /// The bootstrap method handle is one for a field, which has no parameters. The call site throws an exception.
    /// </summary>
    [TestMethod]
    public void BootstrapMethodHandleForField()
    {
        Version = ClassFormatVersion.Java8;
        var method = Compile("()V", code => code.InvokeDynamic(CallSite("run", "()V", Constants.GetOrAddMethodHandle(MethodHandleKind.GetStatic, Field("Box", "volatileA", "I"))), 0, 0).Return());

        method.Error.Should().BeNull();
        method.Stubs["bootstrap2"].Should().Contain("ldstr \"java.lang.invoke.WrongMethodTypeException\"");
    }

    /// <summary>
    /// The JVM allows 255 arguments in a call. Three come from the JVM, and the method handle counts as well, so 251 constants are left.
    /// </summary>
    [TestMethod]
    public void TooManyArguments()
    {
        CompileWithArguments(251).Invoking(m => m.CreateDelegate<Func<int, int>>()(5)).Should().NotThrow();
        CompileWithArguments(252).Invoking(m => m.CreateDelegate<Func<int, int>>()(5)).Should().Throw<JavaError>().WithMessage("java.lang.BootstrapMethodError: too many bootstrap method arguments");

        CompiledMethod CompileWithArguments(int count) => CompileCallSite(
            () => StaticMethodHandle("Bootstrap", "many", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;Ljava/lang/String;[Ljava/lang/Object;)Ljava/lang/invoke/CallSite;"),
            () => Enumerable.Repeat<ConstantHandle>(String("text"), count).ToArray());
    }

    /// <summary>
    /// If the class of the bootstrap method can't be loaded, loading the method handle throws an exception when the call site is linked.
    /// </summary>
    [TestMethod]
    public void BootstrapMethodOfClassThatCannotBeLoaded()
    {
        CompileCallSite(() => StaticMethodHandle("Lost", "plain", PlainDescriptor))
            .Invoking(m => m.CreateDelegate<Func<int, int>>()(5)).Should().Throw<MissingMemberException>();
    }

    /// <summary>
    /// If the descriptor of the call site has a class that can't be loaded, the runtime looks for its method type when the call site is linked.
    /// </summary>
    [TestMethod]
    public void DescriptorWithClassThatCannotBeLoaded()
    {
        Version = ClassFormatVersion.Java8;
        var method = Compile("()Ljava/lang/Object;", code => code.InvokeDynamic(CallSite("find", "()LLost;", StaticMethodHandle("Bootstrap", "plain", PlainDescriptor)), 0, 0).Areturn());
        method.Cil.Should().Equal(
            "ldsfld callSite",
            "call GetTarget<Func<Object>>",
            "callvirt Func<Object>.Invoke",
            "nop",
            "ret");
        method.Stubs["bootstrap2"].Should().Equal(
            "try",
            "call GetCallerID",
            "call MethodHandles.lookup",
            "ldstr \"find\"",
            "ldloca 2",
            "ldstr \"()LLost;\"",
            "call GetCallerID",
            "call DynamicLoadMethodType",
            "call Bootstrap.plain",
            "isinst CallSite",
            "stloc 0",
            "leave L0",
            "catch Exception",
            "stloc 1",
            "leave L0",
            "end",
            "L0:",
            "ldsflda callSite",
            "ldloc 0",
            "ldloc 1",
            "ldstr \"()LLost;\"",
            "call GetCallerID",
            "call DynamicLinkIndyCallSite<Func<Object>>",
            "ldsfld callSite",
            "call GetTarget<Func<Object>>",
            "callvirt Func<Object>.Invoke",
            "ret");
        method.Stubs["callSiteInitializer"].Should().Equal(
            "ldnull",
            "ldftn bootstrap2",
            "newobj Func<Object>",
            "call CreateCallSite<Func<Object>>",
            "stsfld callSite",
            "ret");
    }

    /// <summary>
    /// A float can hold every int and every long, although not exactly.
    /// </summary>
    [TestMethod]
    public void NumbersAreConvertedToFloats()
    {
        var method = CompileCallSite(
            () => StaticMethodHandle("Bootstrap", "floats", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;FFD)Ljava/lang/invoke/CallSite;"),
            () => [Int(1), Long(2), Long(3)]);

        method.CreateDelegate<Func<int, int>>()(5).Should().Be(5);
        Lib.Said.Should().Equal("1 2 3");
    }

    /// <summary>
    /// Every constant becomes an object in an array.
    /// </summary>
    [TestMethod]
    public void EveryConstantCanBeInArray()
    {
        var method = CompileCallSite(
            () => StaticMethodHandle("Bootstrap", "all", "([Ljava/lang/Object;)Ljava/lang/invoke/CallSite;"),
            () => [Int(1), Long(2), Float(3), Double(4), String("text"), Class("Box"), Constants.GetOrAddMethodType("()V")]);

        GetBootstrapCall(method).Where(i => i.StartsWith("call") && i.EndsWith(".valueOf")).Should().Equal("call Integer.valueOf", "call Long.valueOf", "call Float.valueOf", "call Double.valueOf");
        method.CreateDelegate<Func<int, int>>()(5).Should().Be(5);
    }

    /// <summary>
    /// An int can't become anything smaller, although the number would fit. The cast of the object for the int throws the exception.
    /// </summary>
    /// <param name="type">The descriptor of the parameter.</param>
    [TestMethod]
    [DataRow("Z")]
    [DataRow("B")]
    [DataRow("C")]
    [DataRow("S")]
    public void NumberForSmallParameterFails(string type)
    {
        CompileCallSite(() => StaticMethodHandle("Bootstrap", "small", $"(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;{type})Ljava/lang/invoke/CallSite;"), () => [Int(1)])
            .Invoking(m => m.CreateDelegate<Func<int, int>>()(5)).Should().Throw<InvalidCastException>();
    }

    /// <summary>
    /// Only a static method and a constructor can be a bootstrap method. For anything else, loading the method handle throws the right exception, if there is
    /// one.
    /// </summary>
    [TestMethod]
    public void InstanceMethodAsBootstrapMethod()
    {
        var method = CompileCallSite(() => Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeVirtual, Method("Box", "size", "()I")));

        GetBootstrapCall(method).Skip(6).Should().Equal(
            "call DynamicLoadMethodHandle", "pop", "ldstr \"java.lang.invoke.WrongMethodTypeException\"", "newobj JavaError", "throw");
    }

    /// <summary>
    /// Most dynamic call sites create an object for a lambda expression. The runtime can create a class for it at once, so nothing is left of the call site.
    /// </summary>
    [TestMethod]
    public void LambdaIsCreatedAtOnce()
    {
        Version = ClassFormatVersion.Java8;
        Settings = new() { CreatesLambdas = true };
        var method = Compile("()Ljava/lang/Object;", code => code.InvokeDynamic(CallSite("run", "()Ljava/lang/Runnable;", StaticMethodHandle("Bootstrap", "plain", PlainDescriptor)), 0, 0).Areturn());

        method.Cil.Should().StartWith("newobj Box");
        method.Stubs.Should().BeEmpty();
    }

}
