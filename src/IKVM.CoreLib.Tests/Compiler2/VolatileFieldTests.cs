using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Volatile fields. A memory barrier has to stand between a volatile store and the next volatile load (JLS 17.4). It stands after the store, because there are
/// more loads.
/// </summary>
[TestClass]
public class VolatileFieldTests : CompilerTestBase
{

    /// <summary>
    /// One memory barrier is enough for two stores.
    /// </summary>
    [TestMethod]
    public void TwoStoresShareBarrier()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, _) => code
            .Aload0().Iload1().PutField(Field("Subject", "volatileA", "I"))
            .Iload1().PutStatic(Field("Subject", "volatileC", "I"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "volatile",
            "stfld Subject.volatileA",
            "ldarg 1",
            "volatile",
            "stsfld Subject.volatileC",
            "call Thread.MemoryBarrier",
            "ret");
    }

    /// <summary>
    /// The second store may throw an exception, or run a static initializer. Then the first one needs its own barrier.
    /// </summary>
    [TestMethod]
    public void SecondStoreCanThrow()
    {
        Compile(AccessFlag.Public, "m", "(LSubject;I)V", (code, _) => code
            .Aload0().Iload2().PutField(Field("Subject", "volatileA", "I"))
            .Aload1().Iload2().PutField(Field("Subject", "volatileB", "I"))
            .Iload2().PutStatic(Field("Box", "volatileB", "I"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 2",
            "volatile",
            "stfld Subject.volatileA",
            "call Thread.MemoryBarrier",
            "ldarg 1",
            "ldarg 2",
            "volatile",
            "stfld Subject.volatileB",
            "call Thread.MemoryBarrier",
            "ldarg 2",
            "volatile",
            "stsfld Box.volatileB",
            "call Thread.MemoryBarrier",
            "ret");
    }

    /// <summary>
    /// An ordinary field doesn't count.
    /// </summary>
    [TestMethod]
    public void LoadOfOrdinaryField()
    {
        Compile(AccessFlag.Public, "m", "(I)I", (code, _) => code
            .Aload0().Iload1().PutField(Field("Subject", "volatileA", "I"))
            .Aload0().GetField(Field("Subject", "count", "I")).Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "volatile",
            "stfld Subject.volatileA",
            "call Thread.MemoryBarrier",
            "ldarg 0",
            "ldfld Subject.count",
            "ret");
    }

    /// <summary>
    /// A load needs none.
    /// </summary>
    [TestMethod]
    public void NoBarrierForLoads()
    {
        Compile(AccessFlag.Public, "m", "(I)I", (code, _) => code
            .Aload0().GetField(Field("Subject", "volatileA", "I")).GetStatic(Field("Box", "volatileB", "I")).Iadd().Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "volatile",
            "ldfld Subject.volatileA",
            "volatile",
            "ldsfld Box.volatileB",
            "add",
            "ret");
    }

    /// <summary>
    /// Ordinary accesses don't change anything.
    /// </summary>
    [TestMethod]
    public void OrdinaryAccessBetweenStoreAndLoad()
    {
        Compile(AccessFlag.Public, "m", "(I)I", (code, _) => code
            .Aload0().Iload1().PutField(Field("Subject", "volatileA", "I"))
            .Aload0().Aload0().GetField(Field("Subject", "count", "I")).Iconst1().Iadd().PutField(Field("Subject", "count", "I"))
            .Aload0().GetField(Field("Subject", "volatileB", "I")).Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "volatile",
            "stfld Subject.volatileA",
            "call Thread.MemoryBarrier",
            "ldarg 0",
            "ldarg 0",
            "ldfld Subject.count",
            "ldc.i4 1",
            "add",
            "stfld Subject.count",
            "ldarg 0",
            "volatile",
            "ldfld Subject.volatileB",
            "ret");
    }

    /// <summary>
    /// The path without a store needs no barrier.
    /// </summary>
    [TestMethod]
    public void MergePointBetweenStoreAndLoad()
    {
        Compile(AccessFlag.Public, "m", "(I)I", (code, _) =>
        {
            var a = code.DefineLabel();

            code.Iload1().Ifeq(a);
            code.Aload0().Iload1().PutField(Field("Subject", "volatileA", "I"));
            code.MarkLabel(a);
            code.Aload0().Iload1().PutField(Field("Subject", "count", "I"));
            code.Aload0().GetField(Field("Subject", "volatileB", "I")).Ireturn();
        }).Cil.Should().Equal(
            "ldarg 1",
            "brfalse L0",
            "ldarg 0",
            "ldarg 1",
            "volatile",
            "stfld Subject.volatileA",
            "call Thread.MemoryBarrier",
            "L0:",
            "ldarg 0",
            "ldarg 1",
            "stfld Subject.count",
            "ldarg 0",
            "volatile",
            "ldfld Subject.volatileB",
            "ret");
    }

    /// <summary>
    /// There is one memory barrier between the two.
    /// </summary>
    [TestMethod]
    public void BarrierBetweenStoreAndLoad()
    {
        Compile(AccessFlag.Public, "m", "(I)I", (code, _) => code
            .Aload0().Iload1().PutField(Field("Subject", "volatileA", "I"))
            .Aload0().GetField(Field("Subject", "volatileB", "I")).Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "volatile",
            "stfld Subject.volatileA",
            "call Thread.MemoryBarrier",
            "ldarg 0",
            "volatile",
            "ldfld Subject.volatileB",
            "ret");
    }

    /// <summary>
    /// The barrier stands directly after the volatile store, although only an ordinary one follows.
    /// </summary>
    [TestMethod]
    public void OrdinaryStoreAfterStore()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, _) => code
            .Iload1().PutStatic(Field("Box", "volatileA", "I"))
            .Iload1().PutStatic(Field("Subject", "total", "I"))
            .Return()).Cil.Should().Equal(
            "ldarg 1",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "ldarg 1",
            "stsfld Subject.total",
            "ret");
    }

    /// <summary>
    /// At the end of the loop there may be no other access, so the store has its own barrier.
    /// </summary>
    [TestMethod]
    public void StoreBeforeMergePointInLoop()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, _) =>
        {
            var k = code.DefineLabel();

            code.MarkLabel(k);
            code.Iload1().PutStatic(Field("Box", "volatileA", "I"));
            code.Iinc(1, -1);
            code.Iload1().Ifne(k);
            code.Return();
        }).Cil.Should().Equal(
            "L0:",
            "ldarg 1",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "ldarg 1",
            "ldc.i4 -1",
            "add",
            "starg 1",
            "ldarg 1",
            "brtrue L0",
            "ret");
    }

    /// <summary>
    /// Only the paths with a store need a barrier.
    /// </summary>
    [TestMethod]
    public void StoreInOnePathAndLoadAfterMergePoint()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, _) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload1().Ifeq(a);
            code.Iload1().PutStatic(Field("Box", "volatileA", "I"));
            code.MarkLabel(a);
            code.GetStatic(Field("Box", "volatileB", "I")).Iload1().Ifeq(b);
            code.PutStatic(Field("Box", "volatileA", "I"));
            code.Return();
            code.MarkLabel(b);
            code.PutStatic(Field("Box", "volatileA", "I"));
            code.Aload0().GetField(Field("Subject", "volatileB", "I")).Pop();
            code.GetStatic(Field("Subject", "total", "I")).Pop();
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 1",
            "brfalse L0",
            "ldarg 1",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "L0:",
            "volatile",
            "ldsfld Box.volatileB",
            "ldarg 1",
            "brfalse L1",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "ret",
            "L1:",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "ldarg 0",
            "volatile",
            "ldfld Subject.volatileB",
            "pop",
            "ldsfld Subject.total",
            "pop",
            "ret");
    }

    /// <summary>
    /// All volatile stores up to the next volatile load share the last barrier. The store in the array can throw an exception, and the handler may load
    /// a volatile field.
    /// </summary>
    [TestMethod]
    public void LastBarrierIsEnough()
    {
        Compile(AccessFlag.Public, "m", "([II)V", (code, _) =>
        {
            var a = code.DefineLabel();

            code.Iload2().Ifeq(a);
            code.Aload0().Iload2().PutField(Field("Subject", "volatileB", "I"));
            code.MarkLabel(a);
            code.Iload2().PutStatic(Field("Subject", "volatileC", "I"));
            code.Aload1().Iconst1().Iload2().Iastore();
            code.Aload0().Iload2().PutField(Field("Subject", "volatileB", "I"));
            code.Aload0().Iconst1().PutField(Field("Subject", "volatileA", "I"));
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 2",
            "brfalse L0",
            "ldarg 0",
            "ldarg 2",
            "volatile",
            "stfld Subject.volatileB",
            "L0:",
            "ldarg 2",
            "volatile",
            "stsfld Subject.volatileC",
            "call Thread.MemoryBarrier",
            "ldarg 1",
            "ldc.i4 1",
            "ldarg 2",
            "stelem.i4",
            "ldarg 0",
            "ldarg 2",
            "volatile",
            "stfld Subject.volatileB",
            "ldarg 0",
            "ldc.i4 1",
            "volatile",
            "stfld Subject.volatileA",
            "call Thread.MemoryBarrier",
            "ret");
    }

    /// <summary>
    /// Every pair of a store and a load needs its own barrier.
    /// </summary>
    [TestMethod]
    public void StoreBeforeEachLoad()
    {
        Compile(AccessFlag.Public, "m", "([II)V", (code, _) => code
            .Iload2().PutStatic(Field("Box", "volatileA", "I"))
            .GetStatic(Field("Box", "volatileB", "I")).Istore2()
            .Aload1().Iconst0().Iload2().Iastore()
            .Iload2().PutStatic(Field("Box", "volatileA", "I"))
            .Return()).Cil.Should().Equal(
            "ldarg 2",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "volatile",
            "ldsfld Box.volatileB",
            "stloc 0",
            "ldarg 1",
            "ldc.i4 0",
            "ldloc 0",
            "stelem.i4",
            "ldloc 0",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "ret");
    }

    /// <summary>
    /// The method that is called may load a volatile field.
    /// </summary>
    [TestMethod]
    public void CallAfterStore()
    {
        var method = Compile(AccessFlag.Public, "m", "([II)V", (code, _) => code
            .Iload2().PutStatic(Field("Box", "volatileA", "I"))
            .InvokeStatic(Method("Subject", "close", "()V"))
            .Iload2().PutStatic(Field("Box", "volatileA", "I"))
            .Return());
        method.Cil.Should().Equal(
            "ldarg 2",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "ldstr \"java.lang.IncompatibleClassChangeError: static call to non-static method (or v.v.)\"",
            "newobj JavaError",
            "throw",
            "ldarg 2",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "ret");
        method.Warnings.Should().Equal("IncompatibleClassChangeError: static call to non-static method (or v.v.)");
    }

    /// <summary>
    /// Only the path with the store needs a barrier.
    /// </summary>
    [TestMethod]
    public void BranchAfterStore()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, _) =>
        {
            var a = code.DefineLabel();

            code.Iload1().Ifeq(a);
            code.Iload1().PutStatic(Field("Box", "volatileA", "I"));
            code.MarkLabel(a);
            code.GetStatic(Field("Subject", "total", "I")).Pop();
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 1",
            "brfalse L0",
            "ldarg 1",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "L0:",
            "ldsfld Subject.total",
            "pop",
            "ret");
    }

    /// <summary>
    /// The exception handler may load a volatile field.
    /// </summary>
    [TestMethod]
    public void StoreAtEndOfTryBlock()
    {
        Compile(AccessFlag.Public, "m", "(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var h = code.DefineLabel();

            code.MarkLabel(a);
            code.Iload1().PutStatic(Field("Box", "volatileA", "I"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(h);
            code.Pop();
            code.Return();
            method.Catch(a, b, h);
        }).Cil.Should().Equal(
            "try",
            "ldarg 1",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "leave L0",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L1",
            "end",
            "L0:",
            "ret",
            "L1:",
            "ret");
    }

    /// <summary>
    /// <c>a = 1; c = b = 2;</c>
    /// </summary>
    [TestMethod]
    public void ThreeStoresShareBarrier()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, _) => code
            .Aload0().Iconst1().PutField(Field("Subject", "volatileA", "I"))
            .Aload0().Iconst2().DupX1().PutField(Field("Subject", "volatileB", "I"))
            .PutStatic(Field("Subject", "volatileC", "I"))
            .Return()).Cil.Where(i => i == "volatile" || i.StartsWith("st") || i.StartsWith("call")).Should().Equal(
            "volatile",
            "stfld Subject.volatileA",
            "volatile",
            "stfld Subject.volatileB",
            "volatile",
            "stsfld Subject.volatileC",
            "call Thread.MemoryBarrier");
    }

    /// <summary>
    /// The access to a field that doesn't exist throws an exception, so the store before it needs its own barrier.
    /// </summary>
    [TestMethod]
    public void MissingFieldAfterStore()
    {
        var method = Compile("(I)I", code => code
            .Iload0().PutStatic(Field("Box", "volatileA", "I"))
            .GetStatic(Field("Box", "missing", "I"))
            .Ireturn());
        method.Cil.Should().Equal(
            "ldarg 0",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "ldstr \"java.lang.NoSuchFieldError: Box.missing\"",
            "newobj JavaError",
            "throw",
            "nop",
            "ret");
        method.Warnings.Should().Equal("NoSuchFieldError: Box.missing");
    }

    /// <summary>
    /// Any object may arrive at the second store (JVMS 4.10.1.2), so the CIL casts it. That can throw an exception, and the first store needs its own barrier.
    /// </summary>
    [TestMethod]
    public void ValueOfSecondStoreCanThrow()
    {
        Compile(AccessFlag.Public, "m", "(ILjava/lang/Object;)V", (code, _) => code
            .Aload0().Iload1().PutField(Field("Subject", "volatileA", "I"))
            .Aload0().Aload2().PutField(Field("Subject", "volatileShape", "LShape;"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "volatile",
            "stfld Subject.volatileA",
            "call Thread.MemoryBarrier",
            "ldarg 0",
            "ldarg 2",
            "call AssertType<Shape>",
            "volatile",
            "stfld Subject.volatileShape",
            "call Thread.MemoryBarrier",
            "ret");
    }

}
