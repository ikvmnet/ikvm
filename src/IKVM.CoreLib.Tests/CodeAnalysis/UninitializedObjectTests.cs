using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Objects whose constructor hasn't been called yet (JVMS 4.10.1.4 and 4.10.2.4).
/// </summary>
[TestClass]
public class UninitializedObjectTests : VerifierTestBase
{

    /// <summary>
    /// A constructor calls that of the superclass only in one of two paths.
    /// </summary>
    [TestMethod]
    public void ConstructorCallInOnePathFails()
    {
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "(I)V", (code, _) =>
        {
            var e = code.DefineLabel();

            code.Iload1().Ifeq(e);
            code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V"));
            code.MarkLabel(e);
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Constructor must call super() or this() before return (offset 8)");
    }

    /// <summary>
    /// The same if the path without the call comes later in the code.
    /// </summary>
    [TestMethod]
    public void PathWithoutConstructorCallIsVerifiedLast()
    {
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "(I)V", (code, _) =>
        {
            var e = code.DefineLabel();
            var s = code.DefineLabel();
            var a = code.DefineLabel();

            code.Goto(s);
            code.MarkLabel(e);
            code.Return();
            code.MarkLabel(s);
            code.Aload0().Iload1().Ifeq(a);
            code.InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Goto(e);
            code.MarkLabel(a);
            code.Pop();
            code.Goto(e);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Constructor must call super() or this() before return (offset 3)");
    }

    /// <summary>
    /// The same if "this" isn't in local variable 0 any more.
    /// </summary>
    [TestMethod]
    public void PathWithoutConstructorCallAndThis()
    {
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "(I)V", (code, _) =>
        {
            var e = code.DefineLabel();
            var a = code.DefineLabel();

            code.Aload0().Iload1().Ifeq(a);
            code.AconstNull().Astore0();
            code.InvokeSpecial(Method("java/lang/Object", "<init>", "()V"));
            code.MarkLabel(e);
            code.Return();
            code.MarkLabel(a);
            code.Pop();
            code.AconstNull().Astore0();
            code.Goto(e);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Constructor must call super() or this() before return (offset 10)");
    }

    /// <summary>
    /// A constructor has to call another one before it returns.
    /// </summary>
    [TestMethod]
    public void ReturnWithoutConstructorCallFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "()V", (code, _) => code.Return())).Should().Throw<BytecodeVerificationException>().WithMessage("Constructor must call super() or this() before return (offset 0)");
    }

    /// <summary>
    /// An object can't be locked before its constructor has been called.
    /// </summary>
    [TestMethod]
    public void MonitorEnterOnUninitializedObjectFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", code => code.New(Class("Box")).Dup().MonitorEnter().InvokeSpecial(Method("Box", "<init>", "()V")).Return())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected an object, found uninitialized(0) (offset 4)");
    }

    /// <summary>
    /// If the constructor throws, an exception handler can't use the object.
    /// </summary>
    [TestMethod]
    public void ObjectOfFailedConstructorFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(I)V", (code, method) =>
        {
            var n = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(n);
            code.New(Class("Box")).Astore1();
            code.MarkLabel(a);
            code.Aload1().Iload0().InvokeSpecial(Method("Box", "<init>", "(I)V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            method.Frame([StackMapType.Int, n], "java/lang/Throwable");
            code.Pop();
            code.Aload1().InvokeSpecial(Method("Box", "<init>", "()V")).Return();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 10: top is not assignable to uninitialized(0) (offset 6)");
    }

    /// <summary>
    /// The same without stack map frames.
    /// </summary>
    [TestMethod]
    public void ObjectOfFailedConstructorFailsWithoutFrames()
    {
        FluentActions.Invoking(() => Verify("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.New(Class("Box")).Astore1();
            code.MarkLabel(a);
            code.Aload1().Iload0().InvokeSpecial(Method("Box", "<init>", "(I)V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Pop();
            code.Aload1().InvokeSpecial(Method("Box", "<init>", "()V")).Return();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad local variable type: expected an object in local variable 1, found top (offset 11)");
    }

    /// <summary>
    /// If the constructor of the superclass throws, it can't be called again.
    /// </summary>
    [TestMethod]
    public void SecondConstructorCallAfterFailureFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().Iload1().InvokeSpecial(Method("java/lang/Object", "<init>", "(I)V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            method.Frame([StackMapType.UninitializedThis, StackMapType.Int], "java/lang/Throwable");
            code.Pop();
            code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Return();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 6: top is not assignable to uninitializedThis (offset 2)");
    }

    /// <summary>
    /// The same without stack map frames.
    /// </summary>
    [TestMethod]
    public void SecondConstructorCallFailsWithoutFrames()
    {
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.Aload0().Iload1().InvokeSpecial(Method("java/lang/Object", "<init>", "(I)V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Pop();
            code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Return();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad local variable type: expected an object in local variable 0, found top (offset 7)");
    }

    /// <summary>
    /// An object can't be compared before its constructor has been called. HotSpot has only checked that since JDK 27.
    /// </summary>
    [TestMethod]
    public void ComparisonOfUninitializedObjectFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", code =>
        {
            var a = code.DefineLabel();

            code.New(Class("Box")).Dup().IfNull(a);
            code.InvokeSpecial(Method("Box", "<init>", "()V"));
            code.MarkLabel(a);
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected an object, found uninitialized(0) (offset 4)");
    }

    /// <summary>
    /// The constructor has to belong to the class that new names.
    /// </summary>
    [TestMethod]
    public void ConstructorOfOtherClassFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", code => code.New(Class("B")).InvokeSpecial(Method("C", "<init>", "()V")).Return())).Should().Throw<BytecodeVerificationException>().WithMessage("Call to wrong <init> method (offset 3)");
    }

    /// <summary>
    /// A constructor can't be called on an object that has already been initialized.
    /// </summary>
    [TestMethod]
    public void ConstructorOnInitializedObjectFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(Ljava/lang/String;)V", code => code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Return())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad operand type when invoking <init>: java.lang.String (offset 1)");
    }

    /// <summary>
    /// A constructor can store in the fields of its own class before it calls another one.
    /// </summary>
    [TestMethod]
    public void FieldStoreBeforeConstructorCall()
    {
        Version = ClassFormatVersion.Java8;
        Verify(AccessFlag.Public, "<init>", "(I)V", (code, _) => code
            .Aload0().Iload1().PutField(Field("Subject", "size", "I"))
            .Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Return());
    }

    /// <summary>
    /// It can't load them.
    /// </summary>
    [TestMethod]
    public void FieldLoadBeforeConstructorCallFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "()V", (code, _) => code
            .Aload0().GetField(Field("Subject", "size", "I")).Pop()
            .Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Return())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected Subject, found uninitializedThis (offset 1)");
    }

    /// <summary>
    /// It can't store in those of the superclass.
    /// </summary>
    [TestMethod]
    public void InheritedFieldStoreBeforeConstructorCallFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "(I)V", (code, _) => code
            .Aload0().Iload1().PutField(Field("java/lang/Object", "size", "I"))
            .Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Return())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected java.lang.Object, found uninitializedThis (offset 2)");
    }

    /// <summary>
    /// The constant has to name the class of the constructor, even if this class has the field.
    /// </summary>
    [TestMethod]
    public void FieldStoreThroughSubclassBeforeConstructorCallFails()
    {
        Version = ClassFormatVersion.Java8;
        ClassName = "other/Base";
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "(I)V", (code, _) => code
            .Aload0().Iload1().PutField(Field("Derived", "size", "I"))
            .Aload0().InvokeSpecial(Method("Root", "<init>", "()V")).Return())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected Derived, found uninitializedThis (offset 2)");
    }

    /// <summary>
    /// The object has to be of the class that has the field.
    /// </summary>
    [TestMethod]
    public void FieldStoreInOtherObjectFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(Ljava/lang/String;I)V", code => code.Aload0().Iload1().PutField(Field("Subject", "size", "I")).Return())).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected Subject, found java.lang.String (offset 2)");
    }

    /// <summary>
    /// When new is executed again, the local variable with its last object can't be used any more.
    /// </summary>
    [TestMethod]
    public void ObjectOfFormerIterationFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, method) =>
        {
            var a = code.DefineLabel();

            code.Return();
            code.MarkLabel(a);
            method.Frame([a]);
            code.New(Class("B")).Pop();
            code.Aload0().Pop();
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad local variable type: expected an object in local variable 0, found top (offset 5)");
    }

    /// <summary>
    /// The exception handler can't tell which of two objects of the same instruction new it gets.
    /// </summary>
    [TestMethod]
    public void HandlerCannotUseFormerObject()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Return();
            code.MarkLabel(a);
            method.Frame([a]);
            code.New(Class("B")).Pop();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            method.Frame([a], "java/lang/Throwable");
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 6: top is not assignable to uninitialized(1) (offset 4)");
    }

    /// <summary>
    /// A branch backwards comes from a place where no constructor has been called.
    /// </summary>
    [TestMethod]
    public void LoopWithoutConstructorCallFails()
    {
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "(I)V", (code, _) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload1().Ifeq(b);
            code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).AconstNull().Astore0();
            code.MarkLabel(a);
            code.Return();
            code.MarkLabel(b);
            code.AconstNull().Astore0();
            code.Goto(a);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Constructor must call super() or this() before return (offset 10)");
    }

    /// <summary>
    /// A frame says that an object of an instruction new is already on the operand stack when the instruction is executed. Nobody could tell the two
    /// apart. Nothing leads there, but the code is verified all the same.
    /// </summary>
    [TestMethod]
    public void ObjectOfSameInstructionOnStackFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, tables) =>
        {
            var instruction = code.DefineLabel();

            code.Return();
            tables.Frame([], instruction);
            code.MarkLabel(instruction).New(Class("Box")).Pop2().Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("The last object of this instruction is still uninitialized on the operand stack (offset 1)");
    }

    /// <summary>
    /// A frame in a constructor has to say that no other constructor has been called yet.
    /// </summary>
    [TestMethod]
    public void FrameThatForgetsUninitializedThisFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "(I)V", (code, tables) =>
        {
            var target = code.DefineLabel();

            code.Iload1().Ifeq(target);
            tables.Frame([StackMapType.Top, StackMapType.Int]);
            code.MarkLabel(target).Goto(target);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 4: no other constructor has been called yet (offset 1)");
    }

    /// <summary>
    /// A frame says that with a local variable. An uninitialized "this" on the operand stack isn't enough.
    /// </summary>
    [TestMethod]
    public void FrameWithUninitializedThisOnlyOnStackFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify(AccessFlag.Public, "<init>", "(I)V", (code, tables) =>
        {
            var target = code.DefineLabel();

            code.Aload0().Iload1().Ifeq(target);
            tables.Frame([StackMapType.Top, StackMapType.Int], StackMapType.UninitializedThis);
            code.MarkLabel(target).InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 5: no other constructor has been called yet (offset 2)");
    }

}
