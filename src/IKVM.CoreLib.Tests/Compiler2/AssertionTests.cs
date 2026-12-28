using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Classes that are compiled without their assertions.
/// </summary>
[TestClass]
public class AssertionTests : CompilerTestBase
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public AssertionTests()
    {
        HasAssertionStatus = true;
        Settings = new() { ParseOptions = ClassFileParseOptions.RemoveAssertions };
    }

    /// <summary>
    /// Nothing is left of an assertion.
    /// </summary>
    [TestMethod]
    public void AssertionIsRemoved()
    {
        Compile("(Ljava/lang/Object;)V", code =>
        {
            var on = code.DefineLabel();

            code.GetStatic(Field("Subject", "$assertionsDisabled", "Z")).Ifne(on);
            code.Aload0().IfNonNull(on);
            code.New(Class("Failure")).Dup().InvokeSpecial(Method("Failure", "<init>", "()V")).Athrow();
            code.MarkLabel(on);
            code.Aload0().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The field with the assertion status is a constant, so the static initializer doesn't set it.
    /// </summary>
    [TestMethod]
    public void InitializationOfStatusIsRemoved()
    {
        Compile(AccessFlag.Static, "<clinit>", "()V", (code, _) =>
        {
            var no = code.DefineLabel();
            var store = code.DefineLabel();

            code.Ldc(Class("Subject")).InvokeVirtual(Method("java/lang/Class", "desiredAssertionStatus", "()Z")).Ifne(no);
            code.Iconst1().Goto(store);
            code.MarkLabel(no);
            code.Iconst0();
            code.MarkLabel(store);
            code.PutStatic(Field("Subject", "$assertionsDisabled", "Z"));
            code.Iconst3().PutStatic(Field("Subject", "total", "I"));
            code.Return();
        }).Cil.Should().Equal(
            "ldc.i4 3",
            "stsfld Subject.total",
            "ret");
    }

    /// <summary>
    /// A switch and a try block in the condition of an assertion are removed with it.
    /// </summary>
    [TestMethod]
    public void SwitchAndExceptionHandlerInAssertion()
    {
        Compile("(I)I", (code, method) =>
        {
            var one = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();
            var on = code.DefineLabel();

            code.GetStatic(Field("Subject", "$assertionsDisabled", "Z")).Ifne(on);
            code.Iload0().TableSwitch(on, 1, [one, one]);
            code.MarkLabel(one);
            code.Iload0().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.MarkLabel(end);
            code.Goto(on);
            code.MarkLabel(handler);
            code.Pop();
            code.Goto(on);
            code.MarkLabel(on);
            code.Iload0().Ireturn();
            method.Catch(one, end, handler, "Failure");
        }).Cil.Should().Equal(
            "ldarg 0",
            "ret");
    }

    /// <summary>
    /// The handler of a removed try block stays if another try block uses it.
    /// </summary>
    [TestMethod]
    public void ExceptionHandlerIsNeededElsewhere()
    {
        Compile("(I)I", (code, method) =>
        {
            var begin = code.DefineLabel();
            var on = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(begin);
            code.GetStatic(Field("Subject", "$assertionsDisabled", "Z")).Ifne(on);
            code.Iload0().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.MarkLabel(on);
            code.Iload0().InvokeStatic(Method("Lib", "get", "(I)I"));
            code.MarkLabel(end);
            code.Ireturn();
            code.MarkLabel(handler);
            code.Pop();
            code.Iconst0().Ireturn();
            method.Catch(begin, end, handler, "Failure");
        }).Cil.Should().Equal(
            "try",
            "ldarg 0",
            "call Lib.get",
            "stloc 0",
            "leave L0",
            "catch Failure",
            "pop",
            "leave L1",
            "end",
            "L0:",
            "ldloc 0",
            "ret",
            "L1:",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// Every copy of a subroutine loses its assertion.
    /// </summary>
    [TestMethod]
    public void AssertionInSubroutine()
    {
        Compile("(I)V", code =>
        {
            var sub = code.DefineLabel();
            var on = code.DefineLabel();

            code.Jsr(sub);
            code.Jsr(sub);
            code.Return();
            code.MarkLabel(sub);
            code.Astore1();
            code.GetStatic(Field("Subject", "$assertionsDisabled", "Z")).Ifne(on);
            code.Iload0().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.MarkLabel(on);
            code.Iload0().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.Ret(1);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call Lib.use",
            "ldarg 0",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// An assertion that other code branches into isn't removed there.
    /// </summary>
    [TestMethod]
    public void BranchIntoTest()
    {
        var method = Compile("(I)I", code =>
        {
            var again = code.DefineLabel();
            var on = code.DefineLabel();
            var asked = code.DefineLabel();

            code.MarkLabel(again);
            code.GetStatic(Field("Subject", "$assertionsDisabled", "Z")).Ifne(on);
            code.Iload0().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.MarkLabel(on);
            code.Iload0().Ifne(again);
            code.GetStatic(Field("Subject", "$assertionsDisabled", "Z")).Goto(asked);
            code.MarkLabel(asked);
            code.Ifne(on);
            code.Iload0().Ireturn();
        });
        method.Cil.Should().Equal(
            "L0:",
            "L1:",
            "ldarg 0",
            "brtrue L0",
            "ldstr \"java.lang.NoSuchFieldError: Subject.$assertionsDisabled\"",
            "newobj JavaError",
            "throw",
            "brtrue L1",
            "ldarg 0",
            "ret");
        method.Warnings.Should().Equal("EmittedNoSuchFieldError: Subject.$assertionsDisabled");
    }

}
