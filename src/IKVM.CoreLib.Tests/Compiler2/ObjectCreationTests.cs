using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// New objects. .NET creates one when its constructor is called, Java has a reference to it before.
/// </summary>
[TestClass]
public class ObjectCreationTests : CompilerTestBase
{

    /// <summary>
    /// Nothing is written for new and dup.
    /// </summary>
    [TestMethod]
    public void ObjectIsCreatedByConstructor()
    {
        Compile("()Ljava/lang/Object;", code => code.New(Class("Box")).Dup().InvokeSpecial(Method("Box", "<init>", "()V")).Areturn()).Cil.Should().Equal(
            "newobj Box",
            "ret");
    }

    /// <summary>
    /// The references on the operand stack go through a merge point.
    /// </summary>
    [TestMethod]
    public void ConditionBetweenNewAndConstructor()
    {
        Compile("(I)Ljava/lang/Object;", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.New(Class("Box")).Dup().Iload0().Ifeq(a);
            code.Iconst1().Goto(b);
            code.MarkLabel(a);
            code.Iconst2();
            code.MarkLabel(b);
            code.InvokeSpecial(Method("Box", "<init>", "(I)V")).Areturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldc.i4 1",
            "br L1",
            "L0:",
            "ldc.i4 2",
            "L1:",
            "newobj Box",
            "ret");
    }

    /// <summary>
    /// A constructor may store in its own fields before it calls the one of the superclass.
    /// </summary>
    [TestMethod]
    public void FieldStoreBeforeSuper()
    {
        Compile(AccessFlag.Public, "<init>", "(I)V", (code, _) => code
            .Aload0().Iload1().PutField(Field("Subject", "count", "I"))
            .Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "stfld Subject.count",
            "ldarg 0",
            "call Object..ctor",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The class of the outer object is initialized first.
    /// </summary>
    [TestMethod]
    public void NestedObjectCreation()
    {
        Compile("()Ljava/lang/Object;", code => code
            .New(Class("Box")).Astore0()
            .New(Class("Eager")).Aload0().InvokeSpecial(Method("Box", "<init>", "()V")).Dup().InvokeSpecial(Method("Eager", "<init>", "()V")).Areturn()).Cil.Should().Equal(
            "ldtoken Eager",
            "call RunClassConstructor",
            "newobj Box",
            "pop",
            "newobj Eager",
            "ret");
    }

    /// <summary>
    /// Each local variable has its own variable, or a store in one of them would change both.
    /// </summary>
    [TestMethod]
    public void ThisInTwoLocalVariables()
    {
        Compile(AccessFlag.Public, "<init>", "(LB;I)V", (code, _) =>
        {
            var end = code.DefineLabel();

            code.Aload0().Astore3();
            code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Iload2().Ifeq(end);
            code.Aload1().Astore3();
            code.MarkLabel(end);
            code.Aload0().Aload3().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;Ljava/lang/Object;)V"));
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "pop",
            "ldarg 0",
            "call Object..ctor",
            "ldarg 0",
            "stloc 0",
            "ldarg 2",
            "brfalse L0",
            "ldarg 1",
            "stloc 0",
            "L0:",
            "ldarg 0",
            "ldloc 0",
            "call Lib.use",
            "leave L1",
            "L1:",
            "ret");
    }

    /// <summary>
    /// If nothing happens between new and the constructor, it can't be noticed when the class is initialized.
    /// </summary>
    [TestMethod]
    public void ConstructorInitializesClass()
    {
        Compile("(I)LEager;", code => code.New(Class("Eager")).Dup().Iload0().Iconst2().InvokeSpecial(Method("Eager", "<init>", "(II)V")).Areturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 2",
            "newobj Eager",
            "ret");
    }

    /// <summary>
    /// A call between new and the constructor could see whether the class is initialized.
    /// </summary>
    [TestMethod]
    public void ArgumentWithCall()
    {
        Compile("()LEager;", code => code
            .New(Class("Eager")).Dup().InvokeStatic(Method("Lib", "next", "()I")).InvokeSpecial(Method("Eager", "<init>", "(I)V")).Areturn()).Cil.Should().Equal(
            "ldtoken Eager",
            "call RunClassConstructor",
            "call Lib.next",
            "newobj Eager",
            "ret");
    }

    /// <summary>
    /// A constant can't throw and does nothing that others can see.
    /// </summary>
    [TestMethod]
    public void ArgumentIsNumber()
    {
        Compile("()Ljava/lang/Object;", code => code.New(Class("Eager")).Dup().Dconst1().InvokeSpecial(Method("Eager", "<init>", "(D)V")).Areturn()).Cil.Should().Equal(
            "ldc.r8 1",
            "newobj Eager",
            "ret");
    }

    /// <summary>
    /// Neither can several constants.
    /// </summary>
    [TestMethod]
    public void ArgumentsAreConstants()
    {
        Compile("()Ljava/lang/Object;", code => code
            .New(Class("Eager")).Dup().AconstNull().InvokeSpecial(Method("Eager", "<init>", "(Ljava/lang/String;)V")).Areturn()).Cil.Should().Equal(
            "ldnull",
            "newobj Eager",
            "ret");
    }

    /// <summary>
    /// Neither can arithmetic that doesn't throw.
    /// </summary>
    [TestMethod]
    public void ArgumentsAreComputed()
    {
        Compile("(ID)Ljava/lang/Object;", code => code
            .New(Class("Eager")).Dup().Ldc(String("word")).Iload0().Bipush(7).Imul().I2l().Dload1().D2f().InvokeSpecial(Method("Eager", "<init>", "(Ljava/lang/String;JF)V")).Areturn()).Cil.Should().Equal(
            "ldstr \"word\"",
            "ldarg 0",
            "ldc.i4 7",
            "mul",
            "conv.i8",
            "ldarg 1",
            "conv.r4",
            "newobj Eager",
            "ret");
    }

    /// <summary>
    /// Neither can the load of a local variable.
    /// </summary>
    [TestMethod]
    public void ArgumentIsParameter()
    {
        Compile("(Ljava/lang/Object;)V", code => code
            .New(Class("Eager")).Dup().Aload0().InvokeSpecial(Method("Eager", "<init>", "(Ljava/lang/Object;)V")).Pop()
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "newobj Eager",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Two references to the object are on the operand stack, with another value between them.
    /// </summary>
    [TestMethod]
    public void ReferencesWithValueBetween()
    {
        Compile("(I)V", code => code
            .Iload0().New(Class("B")).DupX1().InvokeSpecial(Method("B", "<init>", "()V")).InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;I)V"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "ldloc 0",
            "newobj B",
            "stloc 1",
            "stloc 2",
            "ldloc 1",
            "ldloc 2",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Only one of the two classes implements the interface.
    /// </summary>
    [TestMethod]
    public void TwoObjectsInSameLocalVariable()
    {
        Compile("(ILB;Ljava/lang/String;)V", code =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifeq(other);
            code.Aload1().Astore3();
            code.Goto(end);
            code.MarkLabel(other);
            code.Aload2().Astore3();
            code.MarkLabel(end);
            code.Aload3().InvokeInterface(InterfaceMethod("Shape", "draw", "()V"), 1, 0);
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldarg 1",
            "stloc 0",
            "br L1",
            "L0:",
            "ldarg 2",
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
    /// If the static initializer throws, the exception handler must find what was in the local variable before.
    /// </summary>
    [TestMethod]
    public void StoreBetweenNewAndConstructorInTryBlock()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Iconst0().Istore0();
            code.MarkLabel(a);
            code.New(Class("Eager")).Dup().Iconst1().Dup().Istore0();
            code.InvokeSpecial(Method("Eager", "<init>", "(I)V")).Pop();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Pop();
            code.Iload0().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.Return();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "ldc.i4 0",
            "stloc 0",
            "try",
            "ldtoken Eager",
            "call RunClassConstructor",
            "ldc.i4 1",
            "dup",
            "stloc 0",
            "newobj Eager",
            "pop",
            "leave L0",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L1",
            "end",
            "L0:",
            "ret",
            "L1:",
            "ldloc 0",
            "call Lib.use",
            "leave L2",
            "L2:",
            "ret");
    }

    /// <summary>
    /// HotSpot allows a constructor to lock "this" before it calls the one of the superclass.
    /// </summary>
    [TestMethod]
    public void LockOnThisBeforeSuper()
    {
        Compile(AccessFlag.Public, "<init>", "()V", (code, _) => code
            .Aload0().MonitorEnter()
            .Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Aload0().MonitorExit()
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "call MonitorEnter",
            "ldarg 0",
            "call Object..ctor",
            "ldarg 0",
            "call MonitorExit",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The uninitialized "this" is only on the operand stack where the two paths meet.
    /// </summary>
    [TestMethod]
    public void UninitializedThisOnlyOnStack()
    {
        Compile(AccessFlag.Public, "<init>", "(I)V", (code, _) =>
        {
            var k = code.DefineLabel();

            code.Aload0().AconstNull().Astore0();
            code.Iload1().Ifeq(k);
            code.Nop();
            code.MarkLabel(k);
            code.InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldnull",
            "pop",
            "ldarg 1",
            "pop",
            "call Object..ctor",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// If an argument initializes another class or can throw an exception, others can tell when the class of the object is initialized. So that happens
    /// where Java does it.
    /// </summary>
    [TestMethod]
    public void ArgumentsThatShowInitialization()
    {
        foreach (var writeArgument in new Action<CodeBuilder>[]
        {
            code => code.Iload0().Iload0().Idiv(),
            code => code.GetStatic(Field("Box", "volatileA", "I")),
            code => code.Aload1().Iload0().Iaload(),
            code => code.InvokeStatic(Method("Lib", "next", "()I")),
            code => code.Aload1().Checkcast(Class("[I")).Pop().Iconst1(),
        })
        {
            Compile("(I[I)Ljava/lang/Object;", code =>
            {
                code.New(Class("Eager")).Dup();
                writeArgument(code);
                code.InvokeSpecial(Method("Eager", "<init>", "(I)V")).Areturn();
            }).Cil.Take(2).Should().Equal("ldtoken Eager", "call RunClassConstructor");
        }
    }

    /// <summary>
    /// The class doesn't have the constructor. It is initialized all the same, before the error is thrown.
    /// </summary>
    [TestMethod]
    public void MissingConstructorAfterInitialization()
    {
        Compile("()Ljava/lang/Object;", code => code
            .New(Class("Eager")).Dup().Lconst0().InvokeSpecial(Method("Eager", "<init>", "(J)V"))
            .Areturn()).Cil.Take(2).Should().Equal("ldtoken Eager", "call RunClassConstructor");
    }

    /// <summary>
    /// A local variable already holds the reference when the constructor is called. .NET only has an object to store afterwards.
    /// </summary>
    [TestMethod]
    public void ReferenceInLocalVariable()
    {
        Compile("()Ljava/lang/Object;", code => code
            .New(Class("Box")).Dup().Astore0().InvokeSpecial(Method("Box", "<init>", "()V"))
            .Aload0().Areturn()).Cil.Should().Equal(
            "newobj Box",
            "dup",
            "stloc 0",
            "pop",
            "ldloc 0",
            "ret");
    }

}
