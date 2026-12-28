using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Tests.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Constructors of a class with a finalizer. The garbage collector must not finalize the object before they end (JLS 12.6).
/// </summary>
[TestClass]
public class FinalizerTests : CompilerTestBase
{

    /// <summary>
    /// The object isn't used any more after the store, so its finalizer could already run while the constructor returns.
    /// </summary>
    [TestMethod]
    public void ConstructorReturns()
    {
        CompileConstructor("(I)V", (code, _) => code
            .Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V"))
            .Aload0().Iload1().PutField(Field("Finalized", "count", "I"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "call Object..ctor",
            "ldarg 0",
            "ldarg 1",
            "stfld Finalized.count",
            "ldarg 0",
            "call GC.KeepAlive",
            "ret");
    }

    /// <summary>
    /// The same if the constructor throws an exception.
    /// </summary>
    [TestMethod]
    public void ConstructorThrows()
    {
        CompileConstructor("(LFailure;)V", (code, _) => code
            .Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V"))
            .Aload1().Athrow()).Cil.Should().Equal(
            "ldarg 0",
            "call Object..ctor",
            "ldarg 1",
            "call UnmapException",
            "ldarg 0",
            "call GC.KeepAlive",
            "throw");
    }

    /// <summary>
    /// A loop without an end also has to keep the object alive.
    /// </summary>
    [TestMethod]
    public void EndlessLoop()
    {
        CompileConstructor("()V", (code, _) =>
        {
            var loop = code.DefineLabel();

            code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V"));
            code.MarkLabel(loop).Goto(loop);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call Object..ctor",
            "L0:",
            "ldarg 0",
            "call GC.KeepAlive",
            "br L0");
    }

    /// <summary>
    /// A switch can lead backwards, too.
    /// </summary>
    [TestMethod]
    public void LoopWithSwitch()
    {
        CompileConstructor("(I)V", (code, _) =>
        {
            var loop = code.DefineLabel();
            var end = code.DefineLabel();

            code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V"));
            code.MarkLabel(loop).Iload1().TableSwitch(loop, 0, [loop, loop, end, end]);
            code.MarkLabel(end).Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "call Object..ctor",
            "L0:",
            "ldarg 1",
            "ldarg 0",
            "call GC.KeepAlive",
            "switch (L0, L0, L1, L1)",
            "br L0",
            "L1:",
            "ldarg 0",
            "call GC.KeepAlive",
            "ret");
    }

    /// <summary>
    /// A fault handler also ends the constructor.
    /// </summary>
    [TestMethod]
    public void EndOfFaultHandler()
    {
        CompileConstructor("()V", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            code.Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V"));
            code.MarkLabel(start).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(end).InvokeStatic(Method("Lib", "close", "()V")).Return();
            code.MarkLabel(handler).Astore1().InvokeStatic(Method("Lib", "close", "()V")).Aload1().Athrow();
            tables.Catch(start, end, handler);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call Object..ctor",
            "try",
            "call Lib.work",
            "leave L0",
            "fault",
            "call Lib.close",
            "ldarg 0",
            "call GC.KeepAlive",
            "endfinally",
            "end",
            "L0:",
            "call Lib.close",
            "ldarg 0",
            "call GC.KeepAlive",
            "leave L1",
            "L1:",
            "ret");
    }

    /// <summary>
    /// The object is kept alive even if the code has stored another one in local variable 0.
    /// </summary>
    [TestMethod]
    public void OtherObjectInLocal0()
    {
        CompileConstructor("(LFinalized;)V", (code, _) => code
            .Aload0().InvokeSpecial(Method("java/lang/Object", "<init>", "()V"))
            .Aload1().Astore0()
            .Aload0().InvokeVirtual(Method("Finalized", "finalize", "()V"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "call Object..ctor",
            "ldarg 1",
            "stloc 0",
            "ldloc 0",
            "callvirt Finalized.finalize",
            "ldarg 0",
            "call GC.KeepAlive",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Compiles a constructor of <see cref="Finalized"/>.
    /// </summary>
    /// <param name="descriptor"></param>
    /// <param name="writeCode"></param>
    /// <returns></returns>
    CompiledMethod CompileConstructor(string descriptor, Action<CodeBuilder, MethodTables> writeCode)
    {
        ClassName = "Finalized";
        return Compile(AccessFlag.Public, "<init>", descriptor, writeCode);
    }

}
