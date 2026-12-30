using System;
using System.Linq;
using System.Reflection.Emit;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The memory barriers that the emitter of the first compiler leaves out.
/// </summary>
[TestClass]
public class MemoryBarrierTests
{

    static readonly FakeClrType s_void = FakeClrType.BuiltIn("System.Void");
    static readonly FakeClrType s_int32 = FakeClrType.BuiltIn("System.Int32");
    static readonly FakeClrType s_test = FakeClrType.Class("Test");

    /// <summary>
    /// Gets how many memory barriers are left in some code.
    /// </summary>
    /// <param name="write"></param>
    /// <returns></returns>
    static int CountBarriers(Action<FakeCodeEmitter> write)
    {
        var il = new FakeCodeEmitter();
        write(il);
        il.Emit(OpCodes.Ret);
        return IlasmSink.Write(FakeClrMethod.Static(s_void, s_test, "method", s_test, s_test, s_int32), il).Split('\n').Count(i => i.Contains("MemoryBarrier"));
    }

    /// <summary>
    /// Writes a store into a volatile field of an object that is an argument.
    /// </summary>
    /// <param name="il"></param>
    /// <param name="argument"></param>
    /// <param name="field"></param>
    /// <param name="writeValue"></param>
    static void EmitStore(FakeCodeEmitter il, int argument, string field, Action<FakeCodeEmitter> writeValue)
    {
        il.EmitLdarg(argument);
        writeValue(il);
        il.Emit(OpCodes.Volatile);
        il.Emit(OpCodes.Stfld, new FakeClrField(s_int32, s_test, field));
        il.EmitMemoryBarrier();
    }

    /// <summary>
    /// The barrier after the last store is enough.
    /// </summary>
    [TestMethod]
    public void StoresInSameObjectShareBarrier()
    {
        CountBarriers(il =>
        {
            il.SetLineNumber(1);
            EmitStore(il, 0, "a", i => i.EmitLdc_I4(1));
            il.SetLineNumber(2);
            EmitStore(il, 0, "b", i => i.EmitLdarg(2));
            il.SetLineNumber(3);
            EmitStore(il, 0, "c", i => i.EmitLdc_I4(1000));
        }).Should().Be(1);
    }

    /// <summary>
    /// The second object may be null. Then an exception handler can load a volatile field before there is another barrier.
    /// </summary>
    [TestMethod]
    public void StoreInOtherObjectCanThrow()
    {
        CountBarriers(il =>
        {
            EmitStore(il, 0, "a", i => i.EmitLdc_I4(1));
            EmitStore(il, 1, "a", i => i.EmitLdc_I4(1));
        }).Should().Be(2);
    }

    /// <summary>
    /// The load of a static field can run a static initializer.
    /// </summary>
    [TestMethod]
    public void ValueCanThrow()
    {
        CountBarriers(il =>
        {
            EmitStore(il, 0, "a", i => i.EmitLdc_I4(1));
            EmitStore(il, 0, "b", i => i.Emit(OpCodes.Ldsfld, new FakeClrField(s_int32, s_test, "c")));
        }).Should().Be(2);
    }

    /// <summary>
    /// The barrier between the stores in two objects stays, because the second object may be null.
    /// </summary>
    [TestMethod]
    public void EveryObjectNeedsBarrier()
    {
        CountBarriers(il =>
        {
            EmitStore(il, 0, "a", i => i.EmitLdc_I4(1));
            EmitStore(il, 0, "b", i => i.EmitLdc_I4(1));
            EmitStore(il, 1, "a", i => i.EmitLdc_I4(1));
            EmitStore(il, 1, "b", i => i.EmitLdc_I4(1));
        }).Should().Be(2);
    }

}
