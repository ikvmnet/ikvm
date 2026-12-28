using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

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

}
