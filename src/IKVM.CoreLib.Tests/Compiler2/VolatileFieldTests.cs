using System;

using FluentAssertions;

using IKVM.ByteCode;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Volatile fields. A volatile store needs a memory barrier before the next volatile load (JLS 17.4).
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
            .Iload1().PutStatic(Field("Box", "volatileB", "I"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "volatile",
            "stfld Subject.volatileA",
            "ldarg 1",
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
    /// It stands after the object.
    /// </summary>
    [TestMethod]
    public void BarrierBeforeLoad()
    {
        Compile(AccessFlag.Public, "m", "(I)I", (code, _) => code
            .Aload0().GetField(Field("Subject", "volatileA", "I")).GetStatic(Field("Box", "volatileB", "I")).Iadd().Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "call Thread.MemoryBarrier",
            "volatile",
            "ldfld Subject.volatileA",
            "call Thread.MemoryBarrier",
            "volatile",
            "ldsfld Box.volatileB",
            "add",
            "ret");
    }

    /// <summary>
    /// Ordinary accesses may be executed before a volatile store, so its barrier waits for the volatile load.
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
            "ldarg 0",
            "ldarg 0",
            "ldfld Subject.count",
            "ldc.i4 1",
            "add",
            "stfld Subject.count",
            "ldarg 0",
            "call Thread.MemoryBarrier",
            "volatile",
            "ldfld Subject.volatileB",
            "ret");
    }

    /// <summary>
    /// The barrier before the load is enough at a merge point, too.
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
            "L0:",
            "ldarg 0",
            "ldarg 1",
            "stfld Subject.count",
            "ldarg 0",
            "call Thread.MemoryBarrier",
            "volatile",
            "ldfld Subject.volatileB",
            "ret");
    }

    /// <summary>
    /// One memory barrier between the two is enough.
    /// </summary>
    [TestMethod]
    public void StoreAndLoadShareBarrier()
    {
        Compile(AccessFlag.Public, "m", "(I)I", (code, _) => code
            .Aload0().Iload1().PutField(Field("Subject", "volatileA", "I"))
            .Aload0().GetField(Field("Subject", "volatileB", "I")).Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "volatile",
            "stfld Subject.volatileA",
            "ldarg 0",
            "call Thread.MemoryBarrier",
            "volatile",
            "ldfld Subject.volatileB",
            "ret");
    }

    /// <summary>
    /// An ordinary store doesn't need a barrier before it.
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
    /// The barrier of the load is enough for a store in one of the paths.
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
            "L0:",
            "call Thread.MemoryBarrier",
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
            "ldarg 0",
            "call Thread.MemoryBarrier",
            "volatile",
            "ldfld Subject.volatileB",
            "pop",
            "ldsfld Subject.total",
            "pop",
            "ret");
    }

    /// <summary>
    /// All volatile stores without a volatile load between them share the last barrier.
    /// </summary>
    [TestMethod]
    public void LastBarrierIsEnough()
    {
        Compile(AccessFlag.Public, "m", "([II)V", (code, _) =>
        {
            var a = code.DefineLabel();

            code.Iload2().PutStatic(Field("Box", "volatileA", "I"));
            code.Aload1().Iconst0().Iload2().Iastore();
            code.GetStatic(Field("Subject", "total", "I")).Pop();
            code.Iload2().Ifeq(a);
            code.Iload2().PutStatic(Field("Box", "volatileB", "I"));
            code.MarkLabel(a);
            code.Iload2().PutStatic(Field("Box", "volatileA", "I"));
            code.Aload1().Iconst1().Iload2().Iastore();
            code.Iload2().PutStatic(Field("Box", "volatileB", "I"));
            code.Iload2().PutStatic(Field("Box", "volatileA", "I"));
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 2",
            "volatile",
            "stsfld Box.volatileA",
            "call Thread.MemoryBarrier",
            "ldarg 1",
            "ldc.i4 0",
            "ldarg 2",
            "stelem.i4",
            "ldsfld Subject.total",
            "pop",
            "ldarg 2",
            "brfalse L0",
            "ldarg 2",
            "volatile",
            "stsfld Box.volatileB",
            "L0:",
            "ldarg 2",
            "volatile",
            "stsfld Box.volatileA",
            "ldarg 1",
            "ldc.i4 1",
            "ldarg 2",
            "stelem.i4",
            "ldarg 2",
            "volatile",
            "stsfld Box.volatileB",
            "ldarg 2",
            "volatile",
            "stsfld Box.volatileA",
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
        method.Warnings.Should().Equal("EmittedIncompatibleClassChangeError: static call to non-static method (or v.v.)");
    }

    /// <summary>
    /// The path that branches has its own store.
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
    /// <c>a = b = c = 1</c>
    /// </summary>
    [TestMethod]
    public void ThreeStoresShareBarrier()
    {
        Compile("()V", code => code
            .Iconst1().PutStatic(Field("Box", "volatileA", "I"))
            .Iconst2().Dup().PutStatic(Field("Box", "volatileB", "I"))
            .PutStatic(Field("Box", "volatileC", "I"))
            .Return()).Cil.Should().Equal(
            "ldc.i4 1",
            "volatile",
            "stsfld Box.volatileA",
            "ldc.i4 2",
            "dup",
            "volatile",
            "stsfld Box.volatileB",
            "volatile",
            "stsfld Box.volatileC",
            "call Thread.MemoryBarrier",
            "ret");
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
        method.Warnings.Should().Equal("EmittedNoSuchFieldError: Box.missing");
    }

}
