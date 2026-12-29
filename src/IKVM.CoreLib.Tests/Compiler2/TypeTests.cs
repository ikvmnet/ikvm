using System;

using FluentAssertions;

using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Classes that are something else in .NET than in Java, and objects whose class the analyzer doesn't know for certain.
/// </summary>
[TestClass]
public class TypeTests : CompilerTestBase
{

    /// <summary>
    /// An object that implements a ghost interface in Java doesn't do so in .NET.
    /// </summary>
    [TestMethod]
    public void CastAndInstanceOfGhostInterface()
    {
        Compile("(Ljava/lang/Object;)I", code => code
            .Aload0().Checkcast(Class("java/lang/CharSequence")).Pop()
            .Aload0().InstanceOf(Class("java/lang/CharSequence")).Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "call CharSequence.Cast",
            "call CharSequence.GetObject",
            "pop",
            "ldarg 0",
            "call CharSequence.IsInstance",
            "nop",
            "ret");
    }

    /// <summary>
    /// In a signature it is a value type, inside of the method an object.
    /// </summary>
    [TestMethod]
    public void GhostInterfaceInSignature()
    {
        Compile("(Ljava/lang/CharSequence;)Ljava/lang/CharSequence;", code => code.Aload0().Areturn()).Cil.Should().Equal(
            "ldarg 0",
            "call CharSequence.GetObject",
            "stloc 0",
            "ldloc 0",
            "call CharSequence.Cast",
            "ret");
    }

    /// <summary>
    /// Only a parameter that is used is converted.
    /// </summary>
    [TestMethod]
    public void UnusedAndChangedGhostParameters()
    {
        Compile("(ILjava/lang/CharSequence;)I", code => code.AconstNull().Astore1().Iload0().Ireturn()).Cil.Should().Equal(
            "ldnull",
            "pop",
            "ldarg 0",
            "ret");
    }

    /// <summary>
    /// The result is converted after the try block.
    /// </summary>
    [TestMethod]
    public void GhostInterfaceReturnedFromTryBlock()
    {
        Compile("(Ljava/lang/CharSequence;)Ljava/lang/CharSequence;", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Aload0().Areturn();
            code.MarkLabel(b);
            code.Pop();
            code.Aload0().Areturn();
            method.Catch(a, b, b);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call CharSequence.GetObject",
            "stloc 0",
            "try",
            "call Lib.work",
            "ldloc 0",
            "stloc 1",
            "leave L0",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L1",
            "end",
            "L1:",
            "ldloc 0",
            "call CharSequence.Cast",
            "ret",
            "L0:",
            "ldloc 1",
            "call CharSequence.Cast",
            "ret");
    }

    /// <summary>
    /// It is called with the address of the value.
    /// </summary>
    [TestMethod]
    public void MethodOfValueType()
    {
        Compile("(LPoint;)I", code => code.Aload0().InvokeVirtual(Method("Point", "getX", "()I")).Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "box Point",
            "stloc 0",
            "ldloc 0",
            "unbox Point",
            "call Point.getX",
            "nop",
            "ret");
    }

    /// <summary>
    /// The argument leaves the stack until the object has been converted.
    /// </summary>
    [TestMethod]
    public void MethodOfValueTypeWithArgument()
    {
        Compile("(LPoint;I)I", code => code.Aload0().Iload1().InvokeVirtual(Method("Point", "plus", "(I)I")).Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "box Point",
            "stloc 0",
            "ldloc 0",
            "ldarg 1",
            "stloc 1",
            "unbox Point",
            "ldloc 1",
            "call Point.plus",
            "nop",
            "ret");
    }

    /// <summary>
    /// The components are values, and the code works with objects.
    /// </summary>
    [TestMethod]
    public void ArrayOfValueType()
    {
        Compile("([LPoint;[Ljava/lang/Object;)V", code => code
            .Aload0().Iconst0().Aload0().Iconst1().Aaload().Aastore()
            .Aload1().Iconst0().Aload1().Iconst1().Aaload().Aastore()
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 0",
            "ldarg 0",
            "ldc.i4 1",
            "ldelema Point",
            "ldobj Point",
            "box Point",
            "stloc 0",
            "ldelema Point",
            "ldloc 0",
            "unbox.any Point",
            "stobj Point",
            "ldarg 1",
            "ldc.i4 0",
            "ldarg 1",
            "ldc.i4 1",
            "ldelem.ref",
            "stelem.ref",
            "ret");
    }

    /// <summary>
    /// It throws if the array is null.
    /// </summary>
    [TestMethod]
    public void StoreInArrayOfValueType()
    {
        Compile("([LPoint;Ljava/lang/Object;)V", code => code.Aload0().Iconst0().Aload1().Aastore().AconstNull().Iconst0().Aload1().Aastore().Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 0",
            "ldarg 1",
            "stloc 0",
            "ldelema Point",
            "ldloc 0",
            "unbox.any Point",
            "stobj Point",
            "ldnull",
            "ldc.i4 0",
            "ldarg 1",
            "stelem.ref",
            "ret");
    }

    /// <summary>
    /// The code throws an InstantiationError when it is executed.
    /// </summary>
    [TestMethod]
    public void AbstractClassCannotBeInstantiated()
    {
        var method = Compile("()V", code => code
            .New(Class("Shapeless")).Dup().InvokeSpecial(Method("Shapeless", "<init>", "()V")).Pop()
            .New(Class("Eager")).Dup().InvokeSpecial(Method("Eager", "<init>", "()V")).Pop()
            .Return());
        method.Cil.Should().Equal(
            "ldstr \"java.lang.InstantiationError: Shapeless\"",
            "newobj JavaError",
            "throw",
            "newobj Shapeless",
            "pop",
            "newobj Eager",
            "pop",
            "leave L0",
            "L0:",
            "ret");
        method.Warnings.Should().Equal("InstantiationError: Shapeless");
    }

    /// <summary>
    /// The class is looked for when the code is executed.
    /// </summary>
    [TestMethod]
    public void InstanceOfClassThatCannotBeLoaded()
    {
        Compile("(Ljava/lang/Object;)I", code =>
        {
            var no = code.DefineLabel();

            code.Aload0().InstanceOf(Class("Lost")).Ifeq(no);
            code.Aload0().InstanceOf(Class("Lost")).Ireturn();
            code.MarkLabel(no);
            code.Iconst2().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "brtrue L0",
            "pop",
            "ldc.i4 0",
            "br L1",
            "L0:",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicInstanceOf",
            "L1:",
            "brfalse L2",
            "ldarg 0",
            "dup",
            "brtrue L3",
            "pop",
            "ldc.i4 0",
            "br L4",
            "L3:",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicInstanceOf",
            "L4:",
            "nop",
            "ret",
            "L2:",
            "ldc.i4 2",
            "ret");
    }

    /// <summary>
    /// The result is a number then, so the branch compares it with 0.
    /// </summary>
    [TestMethod]
    public void NegatedInstanceOfClassThatCannotBeLoaded()
    {
        Compile("(Ljava/lang/Object;)Z", code =>
        {
            var no = code.DefineLabel();
            var end = code.DefineLabel();

            code.Aload0().InstanceOf(Class("Lost")).Ifne(no);
            code.Iconst1().Goto(end);
            code.MarkLabel(no);
            code.Iconst0();
            code.MarkLabel(end);
            code.Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "brtrue L0",
            "pop",
            "ldc.i4 0",
            "br L1",
            "L0:",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicInstanceOf",
            "L1:",
            "ldc.i4 0",
            "ceq",
            "ret");
    }

    /// <summary>
    /// It is used where a class is needed that is known. .NET has to look at the object.
    /// </summary>
    [TestMethod]
    public void ObjectOfClassThatCannotBeLoaded()
    {
        Compile("(LLost;Ljava/lang/Object;)V", code => code.Aload0().Astore1().Aload0().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V")).Return()).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "brfalse L0",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicCast",
            "L0:",
            "stloc 0",
            "ldloc 0",
            "pop",
            "ldloc 0",
            "call Lib.use",
            "leave L1",
            "L1:",
            "ret");
    }

    /// <summary>
    /// Another package can return objects of classes that only it can use, and take them back. .NET throws an exception for a cast to such a class,
    /// so nothing looks at the argument.
    /// </summary>
    [TestMethod]
    public void ArgumentOfInaccessibleClass()
    {
        var method = Compile("()V", code => code
            .InvokeStatic(Method("other/Factory", "createCircle", "()Lother/HiddenCircle;"))
            .InvokeStatic(Method("other/Factory", "use", "(Lother/HiddenShape;)V"))
            .Return());

        method.Cil.Should().Equal(
            "call Factory.createCircle",
            "call Factory.use",
            "leave L0",
            "L0:",
            "ret");
        method.CreateDelegate<Action>()();
        Lib.Said.Should().Equal("HiddenCircle");
    }

    /// <summary>
    /// The same with one of two objects, whose common superclass can't be used either.
    /// </summary>
    [TestMethod]
    public void MergedObjectsOfInaccessibleClasses()
    {
        var method = Compile("(I)V", code =>
        {
            var other = code.DefineLabel();
            var use = code.DefineLabel();

            code.Iload0().Ifeq(other);
            code.InvokeStatic(Method("other/Factory", "createCircle", "()Lother/HiddenCircle;")).Goto(use);
            code.MarkLabel(other).InvokeStatic(Method("other/Factory", "createSquare", "()Lother/HiddenSquare;"));
            code.MarkLabel(use).InvokeStatic(Method("other/Factory", "use", "(Lother/HiddenShape;)V")).Return();
        });

        method.Cil.Should().NotContain(i => i.StartsWith("castclass"));
        method.CreateDelegate<Action<int>>()(1);
        method.CreateDelegate<Action<int>>()(0);
        Lib.Said.Should().Equal("HiddenCircle", "HiddenSquare");
    }

    /// <summary>
    /// A class that isn't public is internal in .NET, so all code of the same assembly can use it. Then an object that the analyzer has accepted without
    /// knowing its class is checked. Otherwise the method that is called would work with an object that is something else.
    /// </summary>
    [TestMethod]
    public void UncheckedArgumentOfInaccessibleClassInSameAssembly()
    {
        Settings = new() { HasOneAssembly = true };

        var method = Compile("(Lmissing/Lost;)V", code => code.Aload0().InvokeStatic(Method("other/Factory", "use", "(Lother/HiddenShape;)V")).Return());

        method.Cil.Should().Contain("castclass HiddenShape");
        FluentActions.Invoking(() => method.CreateDelegate<Action<object>>()("text")).Should().Throw<InvalidCastException>();
        method.CreateDelegate<Action<object>>()(new HiddenCircle());
        Lib.Said.Should().Equal("HiddenCircle");
    }

    /// <summary>
    /// The same with an interface. The verification of the JVM accepts any object for it, and the call throws an IncompatibleClassChangeError.
    /// </summary>
    [TestMethod]
    public void ArgumentWithoutInaccessibleInterfaceInSameAssembly()
    {
        Settings = new() { HasOneAssembly = true };

        var method = Compile("()V", code => code.Ldc(String("text")).InvokeStatic(Method("other/Factory", "speak", "(Lother/HiddenSpeaker;)V")).Return());

        FluentActions.Invoking(() => method.CreateDelegate<Action>()()).Should().Throw<JavaError>().WithMessage("java.lang.IncompatibleClassChangeError");
    }

    /// <summary>
    /// All instructions that create an array.
    /// </summary>
    [TestMethod]
    public void CreationOfArrays()
    {
        Compile("([Ljava/lang/String;I)V", code => code
            .Aload0().Arraylength().Newarray(8).Pop()
            .Aload0().Iconst0().Aload0().Iload1().Aaload().Aastore()
            .Iconst2().Iconst3().Multianewarray(Class("[[I"), 2).Pop()
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldlen",
            "conv.i4",
            "newarr Byte",
            "pop",
            "ldarg 0",
            "ldc.i4 0",
            "ldarg 0",
            "ldarg 1",
            "ldelem.ref",
            "stelem.ref",
            "ldc.i4 2",
            "ldc.i4 3",
            "ldc.i4 2",
            "newarr Int32",
            "stloc 0",
            "stloc 1",
            "ldloc 0",
            "ldc.i4 1",
            "ldloc 1",
            "stelem.i4",
            "stloc 1",
            "ldloc 0",
            "ldc.i4 0",
            "ldloc 1",
            "stelem.i4",
            "ldtoken Int32[][]",
            "ldloc 0",
            "call Multianewarray",
            "castclass Int32[][]",
            "pop",
            "ret");
    }

    /// <summary>
    /// .NET knows as well that both classes implement the interface.
    /// </summary>
    [TestMethod]
    public void MergedObjectsWithSameInterface()
    {
        Compile("(ILB;LC;)V", code =>
        {
            var other = code.DefineLabel();
            var both = code.DefineLabel();

            code.Iload0().Ifeq(other);
            code.Aload1().Goto(both);
            code.MarkLabel(other);
            code.Aload2();
            code.MarkLabel(both);
            code.InvokeInterface(InterfaceMethod("Shape", "draw", "()V"), 1, 0);
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldarg 1",
            "br L1",
            "L0:",
            "ldarg 2",
            "L1:",
            "call AssertType<Shape>",
            "callvirt Shape.draw",
            "leave L2",
            "L2:",
            "ret");
    }

    /// <summary>
    /// The analyzer accepts any object for an interface (JVMS 4.10.1.2), .NET doesn't.
    /// </summary>
    [TestMethod]
    public void ObjectAsInterface()
    {
        Compile("(ILjava/lang/Object;LCircle;)V", code =>
        {
            var other = code.DefineLabel();
            var both = code.DefineLabel();

            code.Iload0().Ifeq(other);
            code.Aload1().Goto(both);
            code.MarkLabel(other);
            code.Aload2();
            code.MarkLabel(both);
            code.InvokeInterface(InterfaceMethod("Shape", "draw", "()V"), 1, 0);
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldarg 1",
            "br L1",
            "L0:",
            "ldarg 2",
            "L1:",
            "call AssertType<Shape>",
            "callvirt Shape.draw",
            "leave L2",
            "L2:",
            "ret");
    }

    /// <summary>
    /// The object comes from the end of the loop.
    /// </summary>
    [TestMethod]
    public void ObjectAsInterfaceInLoop()
    {
        Compile("(LCircle;Ljava/lang/Object;)V", code =>
        {
            var loop = code.DefineLabel();

            code.Aload0().Astore2();
            code.MarkLabel(loop);
            code.Aload2().InvokeStatic(Method("Lib", "useShape", "(LShape;)V"));
            code.Aload1().Astore2();
            code.Goto(loop);
        }).Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "L0:",
            "ldloc 0",
            "call AssertType<Shape>",
            "call Lib.useShape",
            "ldarg 1",
            "stloc 0",
            "br L0");
    }

    /// <summary>
    /// The object comes through several merge points backwards.
    /// </summary>
    [TestMethod]
    public void ObjectAsInterfaceThroughLoops()
    {
        Compile("(Ljava/lang/Object;)V", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Aload0().Goto(c);
            code.MarkLabel(a);
            code.InvokeInterface(InterfaceMethod("Shape", "draw", "()V"), 1, 0);
            code.Return();
            code.MarkLabel(b);
            code.Goto(a);
            code.MarkLabel(c);
            code.Goto(b);
        }).Cil.Should().Equal(
            "ldarg 0",
            "br L0",
            "L1:",
            "ldloc 0",
            "call AssertType<Shape>",
            "callvirt Shape.draw",
            "leave L2",
            "L2:",
            "ret",
            "L3:",
            "ldloc 0",
            "stloc 0",
            "br L1",
            "L0:",
            "stloc 0",
            "br L3");
    }

    /// <summary>
    /// Only the object that isn't certain to implement the interface is cast.
    /// </summary>
    [TestMethod]
    public void CertainAndUncertainObject()
    {
        Compile("(ILjava/lang/Object;LCircle;)V", code =>
        {
            var a = code.DefineLabel();
            var c = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload0().Ifeq(a);
            code.Aload2().Astore3();
            code.Goto(b);
            code.MarkLabel(a);
            code.Aload1().Goto(c);
            code.MarkLabel(c);
            code.Astore3();
            code.MarkLabel(b);
            code.Aload3().InvokeInterface(InterfaceMethod("Shape", "draw", "()V"), 1, 0);
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldarg 2",
            "stloc 0",
            "br L1",
            "L0:",
            "ldarg 1",
            "stloc 0",
            "L1:",
            "ldloc 0",
            "call AssertType<Shape>",
            "callvirt Shape.draw",
            "leave L2",
            "L2:",
            "ret");
    }

    /// <summary>
    /// An object that wasn't certain to implement the interface isn't after the next merge point, either.
    /// </summary>
    [TestMethod]
    public void UncertainObjectAtMergePoint()
    {
        Compile("(Ljava/lang/Object;I)V", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload1().Ifeq(a);
            code.Iinc(1, 1);
            code.MarkLabel(a);
            code.Iload1().Ifeq(b);
            code.Iinc(1, 1);
            code.MarkLabel(b);
            code.Aload0().InvokeInterface(InterfaceMethod("Shape", "draw", "()V"), 1, 0);
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 1",
            "brfalse L0",
            "ldarg 1",
            "ldc.i4 1",
            "add",
            "starg 1",
            "L0:",
            "ldarg 1",
            "brfalse L1",
            "ldarg 1",
            "ldc.i4 1",
            "add",
            "starg 1",
            "L1:",
            "ldarg 0",
            "call AssertType<Shape>",
            "callvirt Shape.draw",
            "leave L2",
            "L2:",
            "ret");
    }

    /// <summary>
    /// An uncertain object comes back to the beginning of a loop.
    /// </summary>
    [TestMethod]
    public void UncertainObjectInLoop()
    {
        Compile("(ILjava/lang/Object;)V", code =>
        {
            var a = code.DefineLabel();
            var c = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload1().Goto(c);
            code.MarkLabel(c);
            code.Astore2();
            code.Iload0().Ifne(a);
            code.Return();
        }).Cil.Should().Equal(
            "L0:",
            "ldarg 1",
            "pop",
            "ldarg 0",
            "brtrue L0",
            "ret");
    }

    /// <summary>
    /// Two classes without the interface are merged into it.
    /// </summary>
    [TestMethod]
    public void MergedObjectsWithoutInterface()
    {
        Compile("(ILA;Ljava/lang/String;)V", code =>
        {
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Iload0().Ifeq(b);
            code.Aload1().Goto(c);
            code.MarkLabel(b);
            code.Aload2();
            code.MarkLabel(c);
            code.InvokeInterface(InterfaceMethod("Shape", "draw", "()V"), 1, 0);
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldarg 1",
            "br L1",
            "L0:",
            "ldarg 2",
            "L1:",
            "call AssertType<Shape>",
            "callvirt Shape.draw",
            "leave L2",
            "L2:",
            "ret");
    }

    /// <summary>
    /// Two paths bring an int and an object, so the value can't be used. It is popped on both paths.
    /// </summary>
    [TestMethod]
    public void UnusableValueOnStack()
    {
        Compile("(I)V", code =>
        {
            var a = code.DefineLabel();

            code.InvokeStatic(Method("Lib", "next", "()I")).Goto(a);
            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.Return();
        }).Cil.Should().Equal(
            "call Lib.next",
            "call Lib.work",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Null has no class of its own, so the local variable has to hold objects of both.
    /// </summary>
    [TestMethod]
    public void NullMergedWithTwoClasses()
    {
        Compile("(ILA;Ljava/lang/String;)V", code =>
        {
            var first = code.DefineLabel();
            var second = code.DefineLabel();
            var end = code.DefineLabel();

            code.AconstNull().Astore3();
            code.Iload0().Ifeq(second);
            code.Iload0().Ifne(first);
            code.Aload1().Astore3();
            code.MarkLabel(first);
            code.Aload3().InvokeVirtual(Method("A", "draw", "()V"));
            code.Return();
            code.MarkLabel(second);
            code.Iload0().Iflt(end);
            code.Aload2().Astore3();
            code.MarkLabel(end);
            code.Aload3().InvokeVirtual(Method("java/lang/String", "length", "()I")).Pop();
            code.Return();
        }).Cil.Should().Equal(
            "ldnull",
            "stloc 0",
            "ldarg 0",
            "brfalse L0",
            "ldarg 0",
            "brtrue L1",
            "ldarg 1",
            "stloc 0",
            "L1:",
            "ldloc 0",
            "callvirt A.draw",
            "leave L2",
            "L2:",
            "ret",
            "L0:",
            "ldarg 0",
            "ldc.i4 0",
            "blt L3",
            "ldarg 2",
            "stloc 0",
            "L3:",
            "ldloc 0",
            "callvirt String.get_Length",
            "pop",
            "leave L4",
            "L4:",
            "ret");
    }

    /// <summary>
    /// The clone method of an array is that of System.Array. That of any other object belongs to java.lang.Object.
    /// </summary>
    [TestMethod]
    public void CloneOfArray()
    {
        Compile("([ILSubject;)Ljava/lang/Object;", code => code
            .Aload0().InvokeVirtual(Method("java/lang/Object", "clone", "()Ljava/lang/Object;")).Pop()
            .Aload1().InvokeVirtual(Method("java/lang/Object", "clone", "()Ljava/lang/Object;")).Areturn()).Cil.Should().Equal(
            "ldarg 0",
            "callvirt Array.Clone",
            "pop",
            "ldarg 1",
            "call clone",
            "nop",
            "ret");
    }

    /// <summary>
    /// The result of instanceof is a value here, not a condition.
    /// </summary>
    [TestMethod]
    public void InstanceOfAsValue()
    {
        Compile("(Ljava/lang/Object;)I", code => code.Aload0().InstanceOf(Class("Box")).Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "isinst Box",
            "ldnull",
            "cgt.un",
            "ret");
    }

    /// <summary>
    /// Null is on the operand stack where a branch leads backwards. The evaluation stack has to be empty there, so null is pushed again.
    /// </summary>
    [TestMethod]
    public void NullInLoop()
    {
        Compile("(I)V", code =>
        {
            var loop = code.DefineLabel();

            code.AconstNull();
            code.MarkLabel(loop).Iinc(0, -1).Iload0().Ifne(loop);
            code.InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            code.Return();
        }).Cil.Should().Equal(
            "ldnull",
            "stloc 0",
            "L0:",
            "ldnull",
            "ldarg 0",
            "ldc.i4 -1",
            "add",
            "starg 0",
            "ldarg 0",
            "brfalse L1",
            "stloc 0",
            "br L0",
            "L1:",
            "call Lib.use",
            "leave L2",
            "L2:",
            "ret");
    }

}
