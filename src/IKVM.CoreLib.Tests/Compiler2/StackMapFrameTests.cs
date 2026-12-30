using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Methods whose stack map frames say something that the code doesn't.
/// </summary>
[TestClass]
public class StackMapFrameTests : CompilerTestBase
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public StackMapFrameTests() => Version = ClassFormatVersion.Java8;

    /// <summary>
    /// Only a constructor begins with an uninitialized "this". So nothing can lead to such a frame, and nothing is written for it.
    /// </summary>
    [TestMethod]
    public void UninitializedThisOutsideOfConstructor()
    {
        Version = ClassFormatVersion.Java8;
        Compile("(I)I", (code, method) =>
        {
            var b = code.DefineLabel();

            code.Iload0().Ireturn();
            method.Frame([StackMapType.UninitializedThis, StackMapType.Int]);
            code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Aload0().Goto(b);
            code.MarkLabel(b);
            method.Frame([StackMapType.Top, StackMapType.Int], "Subject");
            code.Pop();
            code.Iload1().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ret",
            "ldloc 0",
            "ret");
    }

    /// <summary>
    /// A frame can declare values on the operand stack although nothing leads there.
    /// </summary>
    [TestMethod]
    public void UnreachableCodeWithValuesOnStack()
    {
        Version = ClassFormatVersion.Java8;
        Compile("(I)I", (code, method) =>
        {
            code.Iload0().Ireturn();
            method.Frame([StackMapType.Int], StackMapType.Int, StackMapType.Long);
            code.Lstore0();
            code.Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ret",
            "ldloc 0",
            "ldloc 1",
            "pop",
            "ret");
    }

    /// <summary>
    /// The same with a loop. What comes from its end doesn't bring the values, either.
    /// </summary>
    [TestMethod]
    public void UnreachableLoopWithValueOnStack()
    {
        Version = ClassFormatVersion.Java8;
        Compile("(I)I", (code, method) =>
        {
            var a = code.DefineLabel();

            code.Iload0().Ireturn();
            code.MarkLabel(a);
            method.Frame([StackMapType.Int], StackMapType.Int);
            code.Iinc(0, 1);
            code.Goto(a);
        }).Cil.Should().Equal(
            "ldarg 0",
            "ret",
            "L0:",
            "ldloc 0",
            "stloc 0",
            "br L0");
    }

    /// <summary>
    /// <c>x == 0 ? 1 : 0</c>, but the frame after it declares the number as unusable. .NET has to pop it there, so the branches stay.
    /// </summary>
    [TestMethod]
    public void UnusableResultOfCondition()
    {
        var method = Compile("(I)I", (code, tables) =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifne(other);
            code.Iconst1().Goto(end);
            code.MarkLabel(other);
            tables.Frame([StackMapType.Int]);
            code.Iconst0();
            code.MarkLabel(end);
            tables.Frame([StackMapType.Int], StackMapType.Top);
            code.Iload0().Ireturn();
        });

        method.Cil.Should().Equal(
            "ldarg 0",
            "brtrue L0",
            "ldc.i4 1",
            "pop",
            "br L1",
            "L0:",
            "ldc.i4 0",
            "pop",
            "L1:",
            "ldarg 0",
            "ret");
        method.CreateDelegate<Func<int, int>>()(5).Should().Be(5);
    }

    /// <summary>
    /// The same condition with a value below it that can't be used any more, either from its end on or already in the middle.
    /// </summary>
    /// <param name="isUnusableInMiddle">Whether the frame at the second constant declares it as unusable, too.</param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UnusableValueBelowCondition(bool isUnusableInMiddle)
    {
        var isZero = Compile("(I)I", (code, tables) =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Bipush(7).Iload0().Ifne(other);
            code.Iconst1().Goto(end);
            code.MarkLabel(other);
            tables.Frame([StackMapType.Int], isUnusableInMiddle ? StackMapType.Top : StackMapType.Int);
            code.Iconst0();
            code.MarkLabel(end);
            tables.Frame([StackMapType.Int], StackMapType.Top, StackMapType.Int);
            code.Ireturn();
        }).CreateDelegate<Func<int, int>>();

        isZero(0).Should().Be(1);
        isZero(5).Should().Be(0);
    }

    /// <summary>
    /// Another branch leads to the end of the condition as well, with a number of its own.
    /// </summary>
    [TestMethod]
    public void UnusableValueBelowConditionWithAnotherBranch()
    {
        var method = Compile("(I)I", (code, tables) =>
        {
            var next = code.DefineLabel();
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Bipush(7).Iload0().Ifge(next);
            code.Iconst3().Goto(end);
            code.MarkLabel(next);
            tables.Frame([StackMapType.Int], StackMapType.Int);
            code.Iload0().Ifne(other);
            code.Iconst1().Goto(end);
            code.MarkLabel(other);
            tables.Frame([StackMapType.Int], StackMapType.Top);
            code.Iconst0();
            code.MarkLabel(end);
            tables.Frame([StackMapType.Int], StackMapType.Top, StackMapType.Int);
            code.Ireturn();
        }).CreateDelegate<Func<int, int>>();

        method(-1).Should().Be(3);
        method(0).Should().Be(1);
        method(5).Should().Be(0);
    }

    /// <summary>
    /// A try block begins at the end of the condition.
    /// </summary>
    [TestMethod]
    public void UnusableValueBelowConditionBeforeTryBlock()
    {
        var method = Compile("(I)I", (code, tables) =>
        {
            var other = code.DefineLabel();
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            code.Bipush(7).Iload0().Ifne(other);
            code.Iconst1().Goto(start);
            code.MarkLabel(other);
            tables.Frame([StackMapType.Int], StackMapType.Top);
            code.Iconst0();
            code.MarkLabel(start);
            tables.Frame([StackMapType.Int], StackMapType.Top, StackMapType.Int);
            code.InvokeStatic(Method("Lib", "failIf", "(Z)V")).Bipush(20);
            code.MarkLabel(end).Ireturn();
            code.MarkLabel(handler);
            tables.Frame([StackMapType.Int], "java/lang/RuntimeException");
            code.Pop().IconstM1().Ireturn();
            tables.Catch(start, end, handler, "java/lang/RuntimeException");
        }).CreateDelegate<Func<int, int>>();

        method(0).Should().Be(-1);
        method(5).Should().Be(20);
    }

}
