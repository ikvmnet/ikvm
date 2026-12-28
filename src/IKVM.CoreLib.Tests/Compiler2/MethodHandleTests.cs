using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Calls of the methods of java.lang.invoke.MethodHandle that accept any arguments (JVMS 2.9).
/// </summary>
[TestClass]
public class MethodHandleTests : CompilerTestBase
{

    /// <summary>
    /// The method accepts any arguments, so the runtime creates a method for the descriptor of the call.
    /// </summary>
    [TestMethod]
    public void InvokeExact()
    {
        Compile("(Ljava/lang/invoke/MethodHandle;I)J", code => code
            .Aload0().Iload1().InvokeVirtual(Method("java/lang/invoke/MethodHandle", "invokeExact", "(I)J"))
            .Lreturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "call invokeExact",
            "nop",
            "ret");
    }

    /// <summary>
    /// Only java.lang.invoke can call the static methods of this kind. For all others there is no such method.
    /// </summary>
    [TestMethod]
    public void LinkToStatic()
    {
        compile().Cil.Should().NotContain("call linkToStatic");

        ClassName = "java/lang/invoke/MethodType";
        compile().Cil.Should().Contain("call linkToStatic");

        CompiledMethod compile() => Compile("(ILjava/lang/Object;)V", code => code.Iload0().Aload1().InvokeStatic(Method("java/lang/invoke/MethodHandle", "linkToStatic", "(ILjava/lang/Object;)V")).Return());
    }

    /// <summary>
    /// The method handle is an argument, too, so 254 others are the most.
    /// </summary>
    [TestMethod]
    public void TooManyArguments()
    {
        compile(254).Warnings.Should().BeEmpty();
        compile(255).Warnings.Should().Equal("EmittedLinkageError: bad parameter count");

        CompiledMethod compile(int argumentCount) => Compile("()V", code =>
        {
            code.AconstNull();
            for (var i = 0; i < argumentCount; i++)
                code.Iconst0();

            code.InvokeVirtual(Method("java/lang/invoke/MethodHandle", "invokeExact", "(" + new string('I', argumentCount) + ")V")).Return();
        }, maxStack: 256);
    }

}
