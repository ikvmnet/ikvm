using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Values of type boolean. In the JVM they are ints, of which only the lowest bit counts in some places (JVMS 2.3.4).
/// </summary>
[TestClass]
public class BooleanTests : CompilerTestBase
{

    /// <summary>
    /// The lowest bit is only extracted if a value isn't certain to be 0 or 1.
    /// </summary>
    [TestMethod]
    public void OnlyUnknownIntsAreMasked()
    {
        Compile("(IZ[ZLjava/lang/Object;)Z", code => code
            .Aload2().Iconst0().Iload0().Bastore()
            .Iload1().InvokeStatic(Method("Lib", "use", "(Z)V"))
            .Aload3().InstanceOf(Class("java/lang/String")).InvokeStatic(Method("Lib", "use", "(Z)V"))
            .Aload2().Iconst1().Baload().PutStatic(Field("Subject", "isOpen", "Z"))
            .Iload0().Ireturn()).Cil.Should().Equal(
            "ldarg 2",
            "ldc.i4 0",
            "ldarg 0",
            "ldc.i4 1",
            "and",
            "stelem.i1",
            "ldarg 1",
            "call Lib.use",
            "ldarg 3",
            "call CharSequence.IsInstance",
            "call Lib.use",
            "ldarg 2",
            "ldc.i4 1",
            "ldelem.i1",
            "stsfld Subject.isOpen",
            "ldarg 0",
            "ldc.i4 1",
            "and",
            "ret");
    }

    /// <summary>
    /// A boolean parameter isn't certain to be 0 or 1 any more if the code stores an int in it.
    /// </summary>
    [TestMethod]
    public void ParameterWithStoredIntIsMasked()
    {
        Compile("(ZI)Z", code =>
        {
            var end = code.DefineLabel();

            code.Iload1().Istore0();
            code.Iload1().Ifeq(end);
            code.Iinc(1, 1);
            code.MarkLabel(end);
            code.Iload0().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 1",
            "stloc 0",
            "ldarg 1",
            "brfalse L0",
            "ldarg 1",
            "ldc.i4 1",
            "add",
            "starg 1",
            "L0:",
            "ldloc 0",
            "ldc.i4 1",
            "and",
            "ret");
    }

    /// <summary>
    /// Callers can pass any int for a boolean. It is passed on as it is, but the method returns only the lowest bit.
    /// </summary>
    [TestMethod]
    public void ReturnedParameterIsMasked()
    {
        Compile("(Z)Z", code => code.Iload0().InvokeStatic(Method("Lib", "use", "(Z)V")).Iload0().Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "call Lib.use",
            "ldarg 0",
            "ldc.i4 1",
            "and",
            "ret");
    }

    /// <summary>
    /// Stores in a field or an array only take the lowest bit.
    /// </summary>
    [TestMethod]
    public void StoresAreMasked()
    {
        Compile(AccessFlag.Public, "m", "(Z[Z)V", (code, _) => code
            .Aload0().Iload1().PutField(Field("Subject", "flag", "Z"))
            .Iload1().PutStatic(Field("Subject", "isOpen", "Z"))
            .Aload2().Iconst0().Iload1().Bastore()
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldc.i4 1",
            "and",
            "stfld Subject.flag",
            "ldarg 1",
            "ldc.i4 1",
            "and",
            "stsfld Subject.isOpen",
            "ldarg 2",
            "ldc.i4 0",
            "ldarg 1",
            "ldc.i4 1",
            "and",
            "stelem.i1",
            "ret");
    }

    /// <summary>
    /// Stores in a field only take the lowest bit.
    /// </summary>
    [TestMethod]
    public void FieldStoresAreMasked()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, _) => code
            .Aload0().Iload1().PutField(Field("Subject", "flag", "Z"))
            .Iload1().PutStatic(Field("Subject", "isOpen", "Z"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldc.i4 1",
            "and",
            "stfld Subject.flag",
            "ldarg 1",
            "ldc.i4 1",
            "and",
            "stsfld Subject.isOpen",
            "ret");
    }

    /// <summary>
    /// baload also loads bytes. Only those are masked.
    /// </summary>
    [TestMethod]
    public void ComponentOfBooleanArrayIsNotMasked()
    {
        Compile("([B[ZI)Z", code =>
        {
            var a = code.DefineLabel();

            code.Iload2().Ifeq(a);
            code.Aload0().Iconst0().Baload().Ireturn();
            code.MarkLabel(a);
            code.Aload1().Iconst0().Baload().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 2",
            "brfalse L0",
            "ldarg 0",
            "ldc.i4 0",
            "ldelem.i1",
            "ldc.i4 1",
            "and",
            "ret",
            "L0:",
            "ldarg 1",
            "ldc.i4 0",
            "ldelem.i1",
            "ret");
    }

    /// <summary>
    /// A constant 1 on one path and an int on the other one give an int.
    /// </summary>
    [TestMethod]
    public void MergedBooleanAndIntIsMasked()
    {
        Compile("(II)Z", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload0().Ifeq(a);
            code.Iconst1().Goto(b);
            code.MarkLabel(a);
            code.Iload1();
            code.MarkLabel(b);
            code.Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldc.i4 1",
            "br L1",
            "L0:",
            "ldarg 1",
            "L1:",
            "ldc.i4 1",
            "and",
            "ret");
    }

    /// <summary>
    /// iinc turns a boolean into an int.
    /// </summary>
    [TestMethod]
    public void IncrementedBooleanIsMasked()
    {
        var method = Compile("()Z", code => code.Iconst1().Istore0().Iinc(0, 1).Iload0().Ireturn()).CreateDelegate<Func<bool>>();
        method().Should().Be(false);
    }

    /// <summary>
    /// The exception handler finds the incremented value in the local variable.
    /// </summary>
    [TestMethod]
    public void IncrementedBooleanInTryBlock()
    {
        var method = Compile("(Z)Z", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.Iinc(0, 1);
            code.InvokeStatic(Method("Lib", "fail", "()V"));
            code.MarkLabel(b);
            code.Iconst0().Ireturn();
            code.MarkLabel(h);
            code.Pop();
            code.Iload0().Ireturn();
            method.Catch(a, b, h);
        }).CreateDelegate<Func<bool, bool>>();
        method(true).Should().Be(false);
        method(false).Should().Be(true);
    }

}
