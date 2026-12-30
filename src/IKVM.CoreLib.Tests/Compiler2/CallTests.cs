using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;
using IKVM.CoreLib.Tests.Linking;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Calls, and what has to be done with their arguments.
/// </summary>
[TestClass]
public class CallTests : CompilerTestBase
{

    /// <summary>
    /// A class, a ghost interface, and two classes that can't be loaded.
    /// </summary>
    [TestMethod]
    public void ReceiverOfEachKind()
    {
        var method = Compile("(LBox;Ljava/lang/CharSequence;LGone;LLost;)I", code => code
            .Aload0().InvokeVirtual(Method("Box", "size", "()I")).Aload1().InvokeInterface(InterfaceMethod("java/lang/CharSequence", "length", "()I"), 1, 0).Iadd().Aload2().InvokeVirtual(Method("Gone", "size", "()I")).Iadd().Aload3().InvokeVirtual(Method("Lost", "size", "()I")).Iadd().Ireturn());
        method.Cil.Should().Equal(
            "ldarg 1",
            "call CharSequence.GetObject",
            "stloc 0",
            "ldarg 2",
            "dup",
            "brfalse L0",
            "ldstr \"Gone\"",
            "call GetDynamicClass",
            "call DynamicCast",
            "L0:",
            "stloc 1",
            "ldarg 3",
            "dup",
            "brfalse L1",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicCast",
            "L1:",
            "stloc 2",
            "ldarg 0",
            "callvirt Box.size",
            "ldloc 0",
            "stloc 3",
            "ldloca 4",
            "ldloc 3",
            "stfld CharSequence.__ref",
            "ldloca 4",
            "call CharSequence.length",
            "add",
            "ldloc 1",
            "call stub2",
            "add",
            "ldloc 2",
            "call stub4",
            "add",
            "ret");
        method.Stubs["stub2"].Should().Equal(
            "ldsfld target",
            "brtrue L0",
            "ldc.i4 5",
            "ldstr \"Gone\"",
            "ldstr \"size\"",
            "ldstr \"()I\"",
            "call GetCallerID",
            "call DynamicBinderMemberLookup<Func<Object, Int32>>",
            "volatile",
            "stsfld target",
            "L0:",
            "ldsfld target",
            "ldarg 0",
            "callvirt Func<Object, Int32>.Invoke",
            "ret");
        method.Stubs["stub4"].Should().Equal(
            "ldsfld target3",
            "brtrue L0",
            "ldc.i4 5",
            "ldstr \"Lost\"",
            "ldstr \"size\"",
            "ldstr \"()I\"",
            "call GetCallerID",
            "call DynamicBinderMemberLookup<Func<Object, Int32>>",
            "volatile",
            "stsfld target3",
            "L0:",
            "ldsfld target3",
            "ldarg 0",
            "callvirt Func<Object, Int32>.Invoke",
            "ret");
    }

    /// <summary>
    /// The argument above it has to leave the stack meanwhile.
    /// </summary>
    [TestMethod]
    public void ArgumentBelowAnotherOneIsConverted()
    {
        Compile("(Ljava/lang/String;I)V", code => code.Aload0().Iload1().InvokeStatic(Method("Lib", "print", "(Ljava/lang/CharSequence;I)V")).Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "stloc 0",
            "call CharSequence.Cast",
            "ldloc 0",
            "call Lib.print",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Two arguments are converted, the one between them isn't.
    /// </summary>
    [TestMethod]
    public void ArgumentsAroundAnotherOneAreConverted()
    {
        Compile("(Ljava/lang/String;ILjava/lang/String;)V", code => code
            .Aload0().Iload1().Aload2().InvokeStatic(Method("Lib", "print", "(Ljava/lang/CharSequence;ILjava/lang/CharSequence;)V"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldarg 2",
            "stloc 0",
            "stloc 1",
            "call CharSequence.Cast",
            "ldloc 1",
            "ldloc 0",
            "call CharSequence.Cast",
            "call Lib.print",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// None of the arguments is certain to have the interface of its parameter. The JVM doesn't allow more than 255 arguments, but nothing has refused a
    /// class file with more until now.
    /// </summary>
    /// <param name="count"></param>
    [TestMethod]
    [DataRow(255)]
    [DataRow(256)]
    public void ManyUncheckedArguments(int count)
    {
        var method = Compile("(Ljava/lang/Object;)V", code =>
        {
            for (var i = 0; i < count; i++)
                code.Aload0();

            code.InvokeStatic(Method("Lost", "use", $"({string.Concat(Enumerable.Repeat("LShape;", count))})V")).Return();
        }, maxStack: count);

        method.Cil.Count(i => i == "call AssertType<Shape>").Should().Be(count);
    }

    /// <summary>
    /// The object of a private method may be null, "this" may not.
    /// </summary>
    [TestMethod]
    public void PrivateMethodOfThisNeedsNoNullCheck()
    {
        Compile(AccessFlag.Public, "m", "(LSubject;)V", (code, _) => code
            .Aload0().InvokeSpecial(Method("Subject", "hide", "()V"))
            .Aload1().InvokeSpecial(Method("Subject", "hide", "()V"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "call Subject.hide",
            "ldarg 1",
            "callvirt Subject.hide",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Since Java 11, javac compiles the call of a private method inside of its interface to invokeinterface. No class can override the method, so it is
    /// called directly, and something else has to find out whether the object is null.
    /// </summary>
    [TestMethod]
    public void PrivateMethodOfInterface()
    {
        ClassName = "Named";
        Compile("(LNamed;)V", code => code.Aload0().InvokeInterface(InterfaceMethod("Named", "secret", "()V"), 1, 0).Return()).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "ldvirtftn Object.ToString",
            "pop",
            "call secret",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// If the code stores in local variable 0, it isn't certain to be "this".
    /// </summary>
    [TestMethod]
    public void Local0CanHoldSomethingElse()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, _) =>
        {
            var k = code.DefineLabel();

            code.Iconst3().Istore1();
            code.MarkLabel(k);
            code.Aload0().InvokeSpecial(Method("Subject", "close", "()V"));
            code.AconstNull().Astore0();
            code.Iinc(1, -1);
            code.Iload1().Ifgt(k);
            code.Return();
        }).Cil.Should().Equal(
            "ldc.i4 3",
            "stloc 0",
            "L0:",
            "ldarg 0",
            "dup",
            "ldvirtftn Object.ToString",
            "pop",
            "call Subject.close",
            "ldnull",
            "starg 0",
            "ldloc 0",
            "ldc.i4 -1",
            "add",
            "stloc 0",
            "ldloc 0",
            "ldc.i4 0",
            "bgt L0",
            "ret");
    }

    /// <summary>
    /// As long as nothing is stored in local variable 0, it is "this", also in a loop.
    /// </summary>
    [TestMethod]
    public void ThisIsNeverNull()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, _) =>
        {
            var k = code.DefineLabel();

            code.Iconst3().Istore1();
            code.MarkLabel(k);
            code.Aload0().InvokeSpecial(Method("Subject", "close", "()V"));
            code.AconstNull().Astore2();
            code.Iinc(1, -1);
            code.Iload1().Ifgt(k);
            code.Return();
        }).Cil.Should().Equal(
            "ldc.i4 3",
            "stloc 0",
            "L0:",
            "ldarg 0",
            "call Subject.close",
            "ldloc 0",
            "ldc.i4 -1",
            "add",
            "stloc 0",
            "ldloc 0",
            "ldc.i4 0",
            "bgt L0",
            "ret");
    }

    /// <summary>
    /// The delegate of the call site has to be below the arguments, so those are stored meanwhile.
    /// </summary>
    [TestMethod]
    public void DynamicCallSite()
    {
        Version = ClassFormatVersion.Java8;
        var method = Compile("(Ljava/lang/String;)Ljava/lang/Object;", code => code
            .Nop()
            .Aload0().InvokeDynamic(CallSite("make", "(Ljava/lang/String;)LShape;", StaticMethodHandle("Bootstrap", "plain", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;)Ljava/lang/invoke/CallSite;")), 0, 0).Pop()
            .Aload0().InvokeDynamic(CallSite("make", "(Ljava/lang/String;)LShape;", StaticMethodHandle("Bootstrap", "plain", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;)Ljava/lang/invoke/CallSite;")), 0, 0).Areturn());
        method.Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "ldsfld callSite",
            "call GetTarget<Func<String, Shape>>",
            "ldloc 0",
            "callvirt Func<String, Shape>.Invoke",
            "pop",
            "ldarg 0",
            "stloc 0",
            "ldsfld callSite3",
            "call GetTarget<Func<String, Shape>>",
            "ldloc 0",
            "callvirt Func<String, Shape>.Invoke",
            "nop",
            "ret");
        method.Stubs["bootstrap2"].Should().Equal(
            "try",
            "call GetCallerID",
            "call MethodHandles.lookup",
            "ldstr \"make\"",
            "call LoadMethodType<Func<String, Shape>>",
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
            "call LinkIndyCallSite<Func<String, Shape>>",
            "ldsfld callSite",
            "call GetTarget<Func<String, Shape>>",
            "ldarg 0",
            "callvirt Func<String, Shape>.Invoke",
            "ret");
        method.Stubs["bootstrap4"].Should().Equal(
            "try",
            "call GetCallerID",
            "call MethodHandles.lookup",
            "ldstr \"make\"",
            "call LoadMethodType<Func<String, Shape>>",
            "call Bootstrap.plain",
            "isinst CallSite",
            "stloc 0",
            "leave L0",
            "catch Exception",
            "stloc 1",
            "leave L0",
            "end",
            "L0:",
            "ldsflda callSite3",
            "ldloc 0",
            "ldloc 1",
            "call LinkIndyCallSite<Func<String, Shape>>",
            "ldsfld callSite3",
            "call GetTarget<Func<String, Shape>>",
            "ldarg 0",
            "callvirt Func<String, Shape>.Invoke",
            "ret");
    }

    /// <summary>
    /// Null can be stored in and loaded from like an array, which throws an exception.
    /// </summary>
    [TestMethod]
    public void NullIsAcceptedAsArray()
    {
        Compile("(Ljava/lang/Object;)V", code => code.AconstNull().Iconst0().Aload0().Aastore().Return()).Cil.Should().Equal(
            "ldnull",
            "ldc.i4 0",
            "ldarg 0",
            "stelem.ref",
            "ret");
    }

    /// <summary>
    /// The argument stays where it is even if a stack map frame says that it can't be used.
    /// </summary>
    [TestMethod]
    public void ParameterThatStackMapFrameOmits()
    {
        var method = Compile("(I)I", code =>
        {
            var a = code.DefineLabel();

            code.Iload0().Ifeq(a);
            code.Iconst1().Ireturn();
            code.MarkLabel(a);
            code.Iconst2().Ireturn();
        }).CreateDelegate<Func<int, int>>();
        method(0).Should().Be(2);
        method(5).Should().Be(1);
    }

    /// <summary>
    /// <c>super.open()</c> on "this" and on another object. Only "this" is certain not to be null.
    /// </summary>
    [TestMethod]
    public void InvokeSpecialOfSuperclass()
    {
        ClassName = "Derived";
        Compile(AccessFlag.Public, "m", "(LDerived;)V", (code, _) => code
            .Aload0().InvokeSpecial(Method("other/Base", "open", "()V"))
            .Aload1().InvokeSpecial(Method("other/Base", "open", "()V"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "call Base.open",
            "ldarg 1",
            "dup",
            "ldvirtftn Object.ToString",
            "pop",
            "call Base.open",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// If the class of the object can't be loaded, it isn't certain to be one of the current class. The argument leaves the stack until that has been
    /// checked.
    /// </summary>
    [TestMethod]
    public void InvokeSpecialOnObjectOfClassThatCannotBeLoaded()
    {
        Compile("(LLost;I)V", code => code
            .Aload0().Iload1().InvokeSpecial(Method("Subject", "setCount", "(I)V"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "brfalse L0",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicCast",
            "L0:",
            "stloc 0",
            "ldloc 0",
            "ldarg 1",
            "stloc 1",
            "dup",
            "ldvirtftn Object.ToString",
            "pop",
            "castclass Subject",
            "ldloc 1",
            "call Subject.setCount",
            "leave L1",
            "L1:",
            "ret");
    }

    /// <summary>
    /// A call can be directed to another method with the same class, name and signature.
    /// </summary>
    [TestMethod]
    public void ReplacedMethod()
    {
        var type = TypeSystem.LoadType(TestTypes.Object, "Subject", LoadMode.Link);
        Settings = new() { ReplacedMethods = [JavaClassLibrary.Instance.CreateMethod(type, "close", "()V", [], TestTypes.PrimitiveVoid, typeof(Subject).GetMethod(nameof(Subject.hide))!)] };

        Compile("(LSubject;)V", code => code.Aload0().InvokeVirtual(Method("Subject", "close", "()V")).Return()).Cil.Should().Equal(
            "ldarg 0",
            "callvirt Subject.hide",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// java.lang.Throwable has a clone method of its own in .NET, because System.Exception isn't one of the classes that java.lang.Object stands for. The
    /// constant names that of java.lang.Object, but the object is an exception.
    /// </summary>
    [TestMethod]
    public void CloneOfException()
    {
        ClassName = "Failure";
        CompileInstanceMethod().Cil.Should().Equal("ldarg 0", "call cloneException", "nop", "ret");

        ClassName = "Subject";
        CompileInstanceMethod().Cil.Should().Equal("ldarg 0", "call clone", "nop", "ret");

        CompiledMethod CompileInstanceMethod() => Compile(AccessFlag.Public, "copy", "()Ljava/lang/Object;", (code, _) => code.Aload0().InvokeSpecial(Method("java/lang/Object", "clone", "()Ljava/lang/Object;")).Areturn());
    }

    /// <summary>
    /// A class from <c>Unsafe.defineAnonymousClass</c> clones an object of its host class. Which of the two methods it calls depends on the current class all the
    /// same, because .NET doesn't let it call the protected method of a class that isn't its superclass. Both methods can clone any object.
    /// </summary>
    /// <param name="className"></param>
    /// <param name="hostClassName"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("Failure", "Subject", "cloneException")]
    [DataRow("Subject", "Failure", "clone")]
    public void CloneOfObjectOfHostClass(string className, string hostClassName, string expected)
    {
        ClassName = className;
        Settings = new() { HostClass = TypeSystem.LoadType(TestTypes.Object, hostClassName, LoadMode.Link) };
        Compile($"(L{hostClassName};)Ljava/lang/Object;", code => code.Aload0().InvokeSpecial(Method("java/lang/Object", "clone", "()Ljava/lang/Object;")).Areturn()).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "ldvirtftn Object.ToString",
            "pop",
            $"call {expected}",
            "nop",
            "ret");
    }

    /// <summary>
    /// Some methods of the class library look at their caller. In .NET they get what identifies it as a last argument.
    /// </summary>
    [TestMethod]
    public void MethodThatLooksAtItsCaller()
    {
        Compile("()Ljava/lang/Object;", code => code.InvokeStatic(Method("java/lang/invoke/MethodHandles", "lookup", "()Ljava/lang/invoke/MethodHandles$Lookup;")).Areturn()).Cil.Should().Equal(
            "call GetCallerID",
            "call MethodHandles.lookup",
            "nop",
            "ret");
    }

}
