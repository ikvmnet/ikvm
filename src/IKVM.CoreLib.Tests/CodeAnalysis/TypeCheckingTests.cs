using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// What an instruction needs on the operand stack and in the local variables (JVMS 4.10.1.9).
/// </summary>
[TestClass]
public class TypeCheckingTests : VerifierTestBase
{

    /// <summary>
    /// An object can't be added to a number.
    /// </summary>
    [TestMethod]
    public void ObjectInsteadOfIntFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(Ljava/lang/String;)I", code => code.Aload0().Ireturn())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected int, found java.lang.String (offset 1)");
    }

    /// <summary>
    /// Two paths bring a number and an object to the same place of the operand stack.
    /// </summary>
    [TestMethod]
    public void NumberAndObjectOnStackFail()
    {
        FluentActions.Invoking(() => Verify("(I)V", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload0().Ifeq(a);
            code.Iconst1().Goto(b);
            code.MarkLabel(a);
            code.AconstNull();
            code.MarkLabel(b);
            code.Pop();
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 9: both null and boolean on the operand stack (offset 8)");
    }

    /// <summary>
    /// The only thing that a string and an array have in common is java.lang.Object, also if the class of the components can't be loaded.
    /// </summary>
    [TestMethod]
    public void StringMergedWithArrayIsNoArray()
    {
        FluentActions.Invoking(() => Verify("(I[LLost;Ljava/lang/String;)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload0().Ifeq(a);
            code.Aload1().Goto(b);
            code.MarkLabel(a);
            code.Aload2();
            code.MarkLabel(b);
            code.Arraylength().Ireturn();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected an array, found java.lang.Object (offset 9)");
    }

    /// <summary>
    /// There are more values than max_stack allows.
    /// </summary>
    [TestMethod]
    public void StackOverflowFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", code => code.Iconst0().Iconst0().Return(), maxStack: 1)).Should().Throw<BytecodeVerificationException>().WithMessage("Operand stack overflow (offset 1)");
    }

    /// <summary>
    /// A single long needs a max_stack of 2.
    /// </summary>
    [TestMethod]
    public void LongTakesTwoUnitsOfStack()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", code => code.Lconst0().Return(), maxStack: 1)).Should().Throw<BytecodeVerificationException>().WithMessage("Operand stack overflow (offset 0)");
    }

    /// <summary>
    /// The result of an instruction takes the place of its operands.
    /// </summary>
    [TestMethod]
    public void PoppedOperandsMakeRoom()
    {
        Version = ClassFormatVersion.Java8;
        Verify("()V", code => code.Lconst0().L2i().Iconst0().Pop2().Return(), maxStack: 2);
    }

    /// <summary>
    /// The index of a local variable has to be less than max_locals.
    /// </summary>
    [TestMethod]
    public void LocalVariableBeyondMaxLocalsFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(I)I", code => code.Iload0().Iload1().Iadd().Ireturn(), maxLocals: 1)).Should().Throw<BytecodeVerificationException>().WithMessage("Illegal local variable number 1 (offset 1)");
    }

    /// <summary>
    /// There is nothing on the operand stack to store.
    /// </summary>
    [TestMethod]
    public void StoreWithoutValueFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(Ljava/lang/Object;)V", code => code.PutStatic(Field("Subject", "total", "I")).Return(), maxLocals: 1)).Should().Throw<BytecodeVerificationException>().WithMessage("Operand stack underflow (offset 0)");
    }

    /// <summary>
    /// It isn't the int that was in the local variable before.
    /// </summary>
    [TestMethod]
    public void SecondHalfOfLongCannotBeLoaded()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(J)I", code => code.Iconst0().Istore(4).Lload0().Lstore3().Iload(4).Ireturn())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad local variable type: expected int in local variable 4, found top (offset 5)");
    }

    /// <summary>
    /// The method returns an int.
    /// </summary>
    [TestMethod]
    public void LreturnInMethodWithIntFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()I", code => code.Iconst0().Lreturn())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad return type: the method returns int (offset 1)");
    }

    /// <summary>
    /// The method returns a long.
    /// </summary>
    [TestMethod]
    public void IreturnInMethodWithLongFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()J", code => code.Lconst0().Ireturn())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad return type: the method returns long (offset 1)");
    }

    /// <summary>
    /// The method returns an int.
    /// </summary>
    [TestMethod]
    public void FreturnInMethodWithIntFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()I", code => code.Iconst0().Freturn())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad return type: the method returns int (offset 1)");
    }

    /// <summary>
    /// A store into the second local variable of a long destroys it.
    /// </summary>
    [TestMethod]
    public void LongWithOverwrittenHalfCannotBeLoaded()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(JI)J", code => code.Iload2().Istore1().Lload0().Lreturn())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad local variable type: expected long in local variable 0, found top (offset 2)");
    }

    /// <summary>
    /// An assertion that is removed afterwards has to be correct all the same.
    /// </summary>
    [TestMethod]
    public void WrongCodeInAssertionFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(Ljava/lang/Object;)V", (code, method) =>
        {
            var on = code.DefineLabel();

            code.GetStatic(Field("Subject", "$assertionsDisabled", "Z")).Ifne(on);
            code.Iload0().Ifne(on);
            code.New(Class("Failure")).Dup().InvokeSpecial(Method("Failure", "<init>", "()V")).Athrow();
            code.MarkLabel(on);
            method.Frame(["java/lang/Object"]);
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad local variable type: expected int in local variable 0, found java.lang.Object (offset 6)");
    }

    /// <summary>
    /// The verifier accepts every object for an interface, but an array only for the two that all arrays implement (JVMS 4.10.1.2).
    /// </summary>
    /// <param name="type">The descriptor of the value.</param>
    /// <param name="fieldType">The descriptor of the field that it is stored in.</param>
    /// <param name="isAccepted"></param>
    [TestMethod]
    [DataRow("LBox;", "LShape;", true)]
    [DataRow("[I", "Ljava/lang/Cloneable;", true)]
    [DataRow("[Ljava/lang/String;", "Ljava/io/Serializable;", true)]
    [DataRow("[[I", "[Ljava/lang/Cloneable;", true)]
    [DataRow("[I", "LShape;", false)]
    [DataRow("[Ljava/lang/String;", "LShape;", false)]
    [DataRow("[[I", "[LShape;", false)]
    [DataRow("[I", "[LShape;", false)]
    [DataRow("[I", "LBox;", false)]
    public void ArrayAsInterface(string type, string fieldType, bool isAccepted)
    {
        foreach (var version in new[] { ClassFormatVersion.Java5, ClassFormatVersion.Java8 })
        {
            Version = version;
            var verify = () => Verify($"({type})V", code => code.Aload0().PutStatic(Field("Subject", "value", fieldType)).Return());
            if (isAccepted)
                verify.Should().NotThrow();
            else
                verify.Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected *, found * (offset 1)");
        }
    }

    /// <summary>
    /// If a class can't be loaded, its superclasses are unknown, so the verifier accepts it. But its name says whether it is an array, and of what.
    /// </summary>
    /// <param name="type">The class of the value, as in a stack map frame.</param>
    /// <param name="declaredType">The class that the stack map frame declares.</param>
    /// <param name="isAccepted"></param>
    [TestMethod]
    [DataRow("LLost;", "java/lang/String", true)]
    [DataRow("Ljava/lang/String;", "Lost", true)]
    [DataRow("[LLost;", "[Ljava/lang/String;", true)]
    [DataRow("[[I", "[LLost;", true)]
    [DataRow("[LLost;", "[I", false)]
    [DataRow("[I", "[LLost;", false)]
    [DataRow("[[LLost;", "[[I", false)]
    [DataRow("LLost;", "[I", false)]
    [DataRow("[LLost;", "java/lang/String", false)]
    [DataRow("Ljava/lang/String;", "[LLost;", false)]
    public void ClassThatCannotBeLoaded(string type, string declaredType, bool isAccepted)
    {
        Version = ClassFormatVersion.Java8;
        var verify = () => Verify($"({type})V", (code, tables) =>
        {
            var target = code.DefineLabel();

            code.Goto(target);
            tables.Frame([declaredType]);
            code.MarkLabel(target).Return();
        });

        if (isAccepted)
            verify.Should().NotThrow();
        else
            verify.Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 3: * is not assignable to * (offset 0)");
    }

    /// <summary>
    /// Two paths bring different values, so a stack map frame declares that the one on top can't be used. No instruction can even move it.
    /// </summary>
    /// <param name="opCode"></param>
    [TestMethod]
    [DataRow(OpCode.Pop)]
    [DataRow(OpCode.Pop2)]
    [DataRow(OpCode.Dup)]
    [DataRow(OpCode.DupX1)]
    [DataRow(OpCode.Dup2)]
    [DataRow(OpCode.Swap)]
    public void UnusableValueCannotBeMoved(OpCode opCode)
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(ILjava/lang/String;)I", (code, tables) =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iconst1().Iload0().Ifeq(other);
            code.Iload0().Goto(end);

            tables.Frame([StackMapType.Int, "java/lang/String"], StackMapType.Int);
            code.MarkLabel(other).Aload1();

            tables.Frame([StackMapType.Int, "java/lang/String"], StackMapType.Int, StackMapType.Top);
            code.MarkLabel(end).OpCode(opCode).Ireturn();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: a value that can't be used, or half of a long or double (offset 10)");
    }

    /// <summary>
    /// The depth of the operand stack is a number of 16 bits. A method can push more, and must not get back to 0 that way.
    /// </summary>
    [TestMethod]
    public void StackDepthBeyond16BitsFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", code =>
        {
            for (var i = 0; i < 32768; i++)
                code.Lconst0();

            code.Return();
        }, maxStack: ushort.MaxValue)).Should().Throw<BytecodeVerificationException>().WithMessage("Operand stack overflow (offset 32767)");
        FluentActions.Invoking(() => Verify("()V", code =>
        {
            code.Iconst0().Dup();
            for (var i = 0; i < 32767; i++)
                code.Dup2();

            code.Return();
        }, maxStack: ushort.MaxValue)).Should().Throw<BytecodeVerificationException>().WithMessage("Operand stack overflow (offset 32768)");
    }

    /// <summary>
    /// Without a stack map frame, two objects have the type that both have in common. For arrays, the common superclass of their components counts, unless
    /// these are numbers. An object of a class that can't be loaded is accepted as one of the other class.
    /// </summary>
    /// <param name="first">The descriptor of an object.</param>
    /// <param name="second">The descriptor of another one.</param>
    /// <param name="merged">The name of the class that both have in common.</param>
    [TestMethod]
    [DataRow("[LB;", "[LC;", "[LA;")]
    [DataRow("[LB;", "[LBox;", "[Ljava.lang.Object;")]
    [DataRow("[[I", "[LBox;", "[Ljava.lang.Object;")]
    [DataRow("[I", "[J", "java.lang.Object")]
    [DataRow("[I", "[LBox;", "java.lang.Object")]
    [DataRow("[I", "LBox;", "java.lang.Object")]
    [DataRow("LB;", "LShape;", "Shape")]
    [DataRow("LShape;", "LB;", "Shape")]
    [DataRow("LBox;", "LShape;", "java.lang.Object")]
    [DataRow("LBox;", "LLost;", "Box")]
    [DataRow("LB;", "LB;", "B")]
    public void InferredTypeOfTwoObjects(string first, string second, string merged)
    {
        var analysis = Verify($"(I{first}{second})V", code =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifeq(other);
            code.Aload1().Goto(end);
            code.MarkLabel(other).Aload2();
            code.MarkLabel(end).Pop().Return();
        });
        analysis.GetIncomingStack(5)[0].Type.ToString().Should().Be(merged);
    }

    /// <summary>
    /// return and the instructions that return a value aren't interchangeable.
    /// </summary>
    [TestMethod]
    public void ReturnWithAndWithoutValue()
    {
        FluentActions.Invoking(() => Verify("()I", code => code.Return())).Should().Throw<BytecodeVerificationException>().WithMessage("Method expects a return value (offset 0)");
        FluentActions.Invoking(() => Verify("()V", code => code.Iconst0().Ireturn())).Should().Throw<BytecodeVerificationException>().WithMessage("Method does not expect a return value (offset 1)");
    }

    /// <summary>
    /// The parameters are the first local variables, so the method needs that many.
    /// </summary>
    [TestMethod]
    public void TooFewLocalVariablesForParameters()
    {
        FluentActions.Invoking(() => Verify("(JJ)V", code => code.Return(), maxLocals: 3)).Should().Throw<Exception>().WithMessage("*rguments can't fit into locals*");
    }

}
