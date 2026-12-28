using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// Type checking with stack map frames (JVMS 4.7.4 and 4.10.1).
/// </summary>
[TestClass]
public class StackMapTableTests : VerifierTestBase
{

    /// <summary>
    /// Every target of a branch needs a frame.
    /// </summary>
    [TestMethod]
    public void BranchTargetWithoutFrameFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(I)V", code =>
        {
            var a = code.DefineLabel();

            code.Iload0().Ifeq(a);
            code.MarkLabel(a);
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Expecting a stackmap frame at branch target 4 (offset 1)");
    }

    /// <summary>
    /// The class file declares another class than that of the object that arrives.
    /// </summary>
    [TestMethod]
    public void ObjectOfOtherClassFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(Ljava/lang/String;)V", (code, method) =>
        {
            var a = code.DefineLabel();

            code.Goto(a);
            code.MarkLabel(a);
            method.Frame(["B"]);
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 3: java.lang.String is not assignable to B (offset 0)");
    }

    /// <summary>
    /// A frame declares top for a value on the operand stack that is a long.
    /// </summary>
    [TestMethod]
    public void TopInsteadOfLongOnStackFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(J)V", (code, method) =>
        {
            var a = code.DefineLabel();

            code.Lload0().Goto(a);
            code.MarkLabel(a);
            method.Frame([], StackMapType.Top);
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 4: top on the operand stack instead of long (offset 1)");
    }

    /// <summary>
    /// The second frame has no local variables, so it doesn't say that no constructor has been called. Nothing leads there.
    /// </summary>
    [TestMethod]
    public void FrameWithoutUninitializedThis()
    {
        Version = ClassFormatVersion.Java8;
        Verify(AccessFlag.Public, "<init>", "()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var c = code.DefineLabel();

            code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Return();
            code.MarkLabel(a);
            method.Frame([StackMapType.UninitializedThis]);
            code.Goto(a);
            method.Frame([]);
            code.Goto(c);
            code.MarkLabel(c);
            method.Frame([]);
            code.Return();
        });
    }

    /// <summary>
    /// The code after such a frame is verified all the same.
    /// </summary>
    [TestMethod]
    public void WrongCodeAfterUnreachableFrameFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, method) =>
        {
            code.Return();
            method.Frame([StackMapType.UninitializedThis]);
            code.Aload0().InvokeVirtual(Method("java/lang/Object", "hashCode", "()I")).Pop();
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected java.lang.Object, found uninitializedThis (offset 2)");
    }

    /// <summary>
    /// A return without a call of another constructor is only wrong in a constructor.
    /// </summary>
    [TestMethod]
    public void ReturnAfterUnreachableFrame()
    {
        Version = ClassFormatVersion.Java8;
        Verify("()V", (code, method) =>
        {
            code.Return();
            method.Frame([StackMapType.UninitializedThis]);
            code.Return();
        });
    }

    /// <summary>
    /// The values that a frame declares count for the depth of the operand stack.
    /// </summary>
    [TestMethod]
    public void StackDepthAtMergePointCounts()
    {
        Version = ClassFormatVersion.Java8;
        Verify("()V", (code, method) =>
        {
            var a = code.DefineLabel();

            code.Lconst0().Goto(a);
            code.MarkLabel(a);
            method.Frame([], StackMapType.Long);
            code.L2i().Iconst0().Pop2();
            code.Return();
        }, maxStack: 2);
    }

    /// <summary>
    /// A long that a frame declares takes two units of the operand stack.
    /// </summary>
    [TestMethod]
    public void LongInFrameTakesTwoUnits()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, method) =>
        {
            var a = code.DefineLabel();

            code.Lconst0().Goto(a);
            code.MarkLabel(a);
            method.Frame([], StackMapType.Long);
            code.Iconst0().Return();
        }, maxStack: 2)).Should().Throw<BytecodeVerificationException>().WithMessage("Operand stack overflow (offset 4)");
    }

    /// <summary>
    /// An exception handler can't also be reached with an int on the operand stack.
    /// </summary>
    [TestMethod]
    public void HandlerIsReachedWithNumberFirst()
    {
        FluentActions.Invoking(() => Verify("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.Nop();
            code.MarkLabel(b);
            code.Iconst5();
            code.MarkLabel(h);
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 2: both int and java.lang.Throwable on the operand stack (offset 1)");
    }

    /// <summary>
    /// The same if the exception comes first.
    /// </summary>
    [TestMethod]
    public void HandlerIsReachedWithNumberLast()
    {
        FluentActions.Invoking(() => Verify("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.Iload0().Ifeq(a);
            code.Iconst5().Goto(h);
            code.MarkLabel(a);
            code.Nop();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 10: both java.lang.Throwable and int on the operand stack (offset 8)");
    }

    /// <summary>
    /// The offset of an uninitialized type has to be that of an instruction new.
    /// </summary>
    [TestMethod]
    public void UninitializedTypeForOtherInstructionFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, method) =>
        {
            var a = code.DefineLabel();

            code.Nop();
            code.Return();
            code.MarkLabel(a);
            method.Frame([a]);
            code.Return();
        })).Should().Throw<MalformedAttributeException>().WithMessage("StackMapTable format error: bad offset for Uninitialized (offset 2)");
    }

    /// <summary>
    /// It has to be the offset of an instruction at all.
    /// </summary>
    [TestMethod]
    public void UninitializedTypeForWrongOffsetFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, method) =>
        {
            var end = code.DefineLabel();

            code.Return();
            method.Frame([end]);
            code.Return();
            code.MarkLabel(end);
        })).Should().Throw<MalformedAttributeException>().WithMessage("StackMapTable format error: bad offset for Uninitialized (offset 2)");
    }

    /// <summary>
    /// A local variable that a frame doesn't mention can't be used after it.
    /// </summary>
    [TestMethod]
    public void OmittedLocalVariableFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(I)I", (code, method) =>
        {
            code.Iconst1().Istore1();
            method.Frame([StackMapType.Int]);
            code.Iload1().Ireturn();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad local variable type: expected int in local variable 1, found top (offset 2)");
    }

    /// <summary>
    /// Two longs need four units, but the method has only three.
    /// </summary>
    [TestMethod]
    public void TooManyStackItemsFail()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, method) =>
        {
            code.Return();
            method.Frame([], StackMapType.Long, StackMapType.Long);
            code.Return();
        }, maxStack: 3)).Should().Throw<MalformedAttributeException>().WithMessage("StackMapTable format error: too many stack items (offset 1)");
    }

    /// <summary>
    /// A frame declares a type for a local variable that has no value at the branch.
    /// </summary>
    [TestMethod]
    public void UnsetLocalVariableAtBranchFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();

            code.Iload0().Ifeq(a);
            code.MarkLabel(a);
            method.Frame([StackMapType.Int, StackMapType.Int]);
            code.Return();
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 4: top is not assignable to int (offset 1)");
    }

    /// <summary>
    /// The same for an exception handler.
    /// </summary>
    [TestMethod]
    public void UnsetLocalVariableAtHandlerFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.Nop();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            method.Frame([StackMapType.Int, StackMapType.Int], "java/lang/Throwable");
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 2: top is not assignable to int (offset 0)");
    }

    /// <summary>
    /// The same where the code falls through to the frame.
    /// </summary>
    [TestMethod]
    public void UnsetLocalVariableAtNextInstructionFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();

            code.Nop();
            code.MarkLabel(a);
            method.Frame([StackMapType.Int, StackMapType.Int]);
            code.Return();
            method.Frame([StackMapType.Int, StackMapType.Int]);
            code.Goto(a);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 1: top is not assignable to int (offset 0)");
    }

    /// <summary>
    /// The operand stack has another depth than the frame declares.
    /// </summary>
    [TestMethod]
    public void FrameWithOtherStackDepthFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            method.Frame(["java/lang/Object"], "java/lang/Throwable");
            code.Astore1();
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.Aload1();
            method.Frame(["java/lang/Object"]);
            code.Athrow();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 9: 1 values on the operand stack instead of 0 (offset 8)");
    }

    /// <summary>
    /// A frame declares java.lang.Object for an exception, so athrow can't throw it any more.
    /// </summary>
    [TestMethod]
    public void AthrowNeedsThrowable()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(Ljava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            method.Frame(["java/lang/Object"], "java/lang/Throwable");
            code.Astore1();
            code.InvokeStatic(Method("Lib", "one", "()V"));
            code.Aload1();
            method.Frame(["java/lang/Object"], "java/lang/Object");
            code.Athrow();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected java.lang.Throwable, found java.lang.Object (offset 9)");
    }

    /// <summary>
    /// After a merge point a local variable has no type any more, but the frame of the exception handler declares one.
    /// </summary>
    [TestMethod]
    public void HandlerFrameNeedsMoreThanMergePoint()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("(Ljava/lang/String;I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var c = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.Iload1().Ifeq(c);
            code.Nop();
            code.MarkLabel(c);
            method.Frame([StackMapType.Top, StackMapType.Int]);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            method.Frame(["java/lang/String", StackMapType.Int], "java/lang/Throwable");
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 9: top is not assignable to java.lang.String (offset 5)");
    }

    /// <summary>
    /// A frame can't belong to the end of the code.
    /// </summary>
    [TestMethod]
    public void FramePastEndOfCodeFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, method) =>
        {
            code.Return();
            method.Frame([]);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("StackMapTable error: bad offset (offset 1)");
    }

    /// <summary>
    /// A frame can declare a local variable that has no value.
    /// </summary>
    [TestMethod]
    public void TopForUnsetLocalVariable()
    {
        Version = ClassFormatVersion.Java8;
        Verify("(I)V", (code, tables) =>
        {
            var target = code.DefineLabel();

            code.Iload0().Ifeq(target);
            tables.Frame([StackMapType.Int, StackMapType.Top]);
            code.MarkLabel(target).Return();
        });
    }

    /// <summary>
    /// The types that hardly any frame has: a float, a double and null.
    /// </summary>
    [TestMethod]
    public void FrameWithOtherTypes()
    {
        Version = ClassFormatVersion.Java8;
        Verify("(FDI)V", (code, tables) =>
        {
            var target = code.DefineLabel();

            code.AconstNull().Astore(4).Iload3().Ifeq(target);
            tables.Frame([StackMapType.Float, StackMapType.Double, StackMapType.Int, StackMapType.Null]);
            code.MarkLabel(target).Return();
        });
    }

    /// <summary>
    /// An exception handler has nothing but the exception on the operand stack.
    /// </summary>
    [TestMethod]
    public void HandlerWithTwoValuesOnStackFails()
    {
        Version = ClassFormatVersion.Java8;
        FluentActions.Invoking(() => Verify("()V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(start).Nop();
            code.MarkLabel(end).Return();
            tables.Frame([], "java/lang/Throwable", StackMapType.Int);
            code.MarkLabel(handler).Pop2().Return();
            tables.Catch(start, end, handler);
        })).Should().Throw<BytecodeVerificationException>().WithMessage("Inconsistent stackmap frames at branch target 2: 2 values on the operand stack of an exception handler (offset 0)");
    }

}
