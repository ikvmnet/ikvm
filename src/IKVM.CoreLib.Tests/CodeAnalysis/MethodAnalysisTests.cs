using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2;
using IKVM.CoreLib.Tests.Linking;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// What the analyzer finds out about a correct method, for whoever compiles it.
/// </summary>
[TestClass]
public class MethodAnalysisTests : VerifierTestBase
{

    /// <summary>
    /// Lists the types on the operand stack before each instruction, beginning with the bottom of the stack.
    /// </summary>
    /// <param name="analysis"></param>
    /// <returns></returns>
    static string[] GetStacks(MethodAnalysis<TestJavaType> analysis)
    {
        return Enumerable.Range(0, analysis.Code.Count).Select(getStack).ToArray();

        string getStack(int instruction)
        {
            if (!analysis[instruction].IsReachable)
                return "unreachable";

            var stack = analysis.GetIncomingStack(instruction);
            return string.Join(" ", Enumerable.Range(0, stack.Count).Reverse().Select(i => stack[i].Type));
        }
    }

    /// <summary>
    /// The method <c>name</c> in the README of the code analysis. Its table shows these types and variables.
    /// </summary>
    [TestMethod]
    public void ExampleInReadme()
    {
        var analysis = Verify("(Ljava/lang/Object;)Ljava/lang/String;", code =>
        {
            var end = code.DefineLabel();

            code.Ldc(String("none")).Astore1();
            code.Aload0().IfNull(end);
            code.Aload0().InvokeVirtual(Method("java/lang/Object", "toString", "()Ljava/lang/String;")).Astore1();
            code.MarkLabel(end).Aload1().Areturn();
        });

        GetStacks(analysis).Should().Equal("", "java.lang.String", "", "java.lang.Object", "", "java.lang.Object", "java.lang.String", "", "java.lang.String");
        Enumerable.Range(0, analysis.Code.Count).Select(i => analysis[i].Variable.Number).Should().Equal(0, 2, 1, 0, 1, 0, 3, 2, 0);
        analysis.GetVariable(new(2)).Should().Be(analysis.GetVariable(new(3)));
    }

    /// <summary>
    /// A constructor call initializes all references to the object.
    /// </summary>
    [TestMethod]
    public void ObjectIsInitializedByConstructor()
    {
        var analysis = Verify("(I)V", code => code.New(Class("A")).Dup().Astore1().Iload0().InvokeSpecial(Method("A", "<init>", "(I)V")).Aload1().InvokeVirtual(Method("A", "draw", "()V")).Return());

        GetStacks(analysis).Should().Equal(
            "", "uninitialized(0)", "uninitialized(0) uninitialized(0)", "uninitialized(0)", "uninitialized(0) int", "", "A", "");
        analysis.InitializedVariables.ToArray().Select(i => i.ConstructorCall).Should().Equal(4);
    }

    /// <summary>
    /// Without a stack map frame, a value at a merge point has the common superclass of all that arrive.
    /// </summary>
    [TestMethod]
    public void InferredTypeAtMergePoint()
    {
        var analysis = Verify("(ILB;LC;)V", code =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifeq(other);
            code.Aload1().Goto(end);
            code.MarkLabel(other).Aload2();
            code.MarkLabel(end).Astore3().Return();
        });

        GetStacks(analysis).Should().Equal("", "int", "", "B", "", "A", "");
        analysis.GetMergePoint(5).IsDeclared.Should().BeFalse();
    }

    /// <summary>
    /// The analyzer accepts every object for an interface (JVMS 4.10.1.2), .NET doesn't. So the compiler has to know where an object is only
    /// said to implement one.
    /// </summary>
    [TestMethod]
    public void DeclaredInterfaceIsUncertain()
    {
        Version = ClassFormatVersion.Java8;
        var analysis = Verify("(ILB;Ljava/lang/String;)V", (code, tables) =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifeq(other);
            code.Aload1().Goto(end);

            tables.Frame([StackMapType.Int, "B", "java/lang/String"]);
            code.MarkLabel(other).Aload2();

            tables.Frame([StackMapType.Int, "B", "java/lang/String"], "Shape");
            code.MarkLabel(end).InvokeInterface(InterfaceMethod("Shape", "draw", "()V"), 1, 0).Return();
        });

        GetStacks(analysis).Should().Equal("", "int", "", "B", "", "Shape", "");
        analysis.GetMergePoint(5).IsDeclared.Should().BeTrue();
        analysis.GetIncomingStack(5)[0].Type.IsUnchecked.Should().BeTrue();
        analysis.GetConversions(5).Length.Should().Be(1);
    }

    /// <summary>
    /// A long takes two local variables. The second one can't be used, and a store in it makes the first one unusable as well. A merge point after the
    /// store remembers that.
    /// </summary>
    [TestMethod]
    public void LongTakesTwoLocalVariables()
    {
        verify(code => code.Lload0().Pop2(), code => code.Iload1().Pop());
        FluentActions.Invoking(() => verify(code => code.Iload1().Pop(), code => { })).Should().Throw<BytecodeVerificationException>().WithMessage("*expected int in local variable 1, found top*");
        FluentActions.Invoking(() => verify(code => { }, code => code.Lload0().Pop2())).Should().Throw<BytecodeVerificationException>().WithMessage("*expected long in local variable 0, found top*");

        void verify(Action<CodeBuilder> writeBefore, Action<CodeBuilder> writeAfter) => Verify("(JI)V", code =>
        {
            var first = code.DefineLabel();
            var second = code.DefineLabel();

            code.MarkLabel(first);
            writeBefore(code);
            code.Iload2().Ifeq(first);
            code.Iload2().Istore1();
            code.MarkLabel(second);
            writeAfter(code);
            code.Iload2().Ifeq(second);
            code.Return();
        });
    }

    /// <summary>
    /// What nothing leads to isn't executed. In an old class file it isn't verified, either.
    /// </summary>
    [TestMethod]
    public void UnreachableInstructions()
    {
        var analysis = Verify("()V", code =>
        {
            var end = code.DefineLabel();

            code.Goto(end);
            code.Iadd();
            code.MarkLabel(end).Return();
        });

        GetStacks(analysis).Should().Equal("", "unreachable", "");
    }

    /// <summary>
    /// The numbers 0 and 1 are booleans until something else is known. .NET tells booleans and ints apart, Java doesn't.
    /// </summary>
    [TestMethod]
    public void SmallConstantIsBoolean()
    {
        var analysis = Verify("()V", code => code.Iconst1().Iconst2().Iadd().Pop().Return());

        GetStacks(analysis).Should().Equal("", "boolean", "boolean int", "int", "");
    }

    /// <summary>
    /// Every stack map frame can declare 65,535 local variables in one byte, so a class file could use up all memory.
    /// </summary>
    [TestMethod]
    public void NumberOfTypesIsLimited()
    {
        using var mergePoints = new MergePointList<TestJavaType>();
        var mergePoint = new MergePoint();

        mergePoints.TryAddValues(ref mergePoint, localCount: 1 << 26, stackCount: 1).Should().BeFalse();
        mergePoints.TryAddValues(ref mergePoint, localCount: 2, stackCount: 1).Should().BeTrue();
    }

}
