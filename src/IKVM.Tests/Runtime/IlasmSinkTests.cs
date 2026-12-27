using System;
using System.Linq;
using System.Reflection.Emit;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests for <see cref="IlasmSink"/>: the text that it writes, and the broken code that it refuses.
/// </summary>
[TestClass]
public class IlasmSinkTests
{

    static readonly FakeClrType s_void = FakeClrType.BuiltIn("System.Void");
    static readonly FakeClrType s_int32 = FakeClrType.BuiltIn("System.Int32");
    static readonly FakeClrType s_object = FakeClrType.BuiltIn("System.Object");
    static readonly FakeClrType s_exception = FakeClrType.Class("System.Exception");
    static readonly FakeClrType s_test = FakeClrType.Class("Test");

    /// <summary>
    /// Writes code, followed by 'ret', as the body of a method.
    /// </summary>
    static string Write(Action<FakeCodeEmitter> write)
    {
        var il = new FakeCodeEmitter();
        write(il);
        il.Emit(OpCodes.Ret);
        return IlasmSink.Write(FakeClrMethod.Static(s_void, s_test, "method", s_int32), il);
    }

    /// <summary>
    /// Checks that the sink refuses code, with an exception that has the given message.
    /// </summary>
    static void Refuses(string message, Action<FakeCodeEmitter> write)
    {
        FluentActions.Invoking(() => Write(write)).Should().ThrowExactly<InvalidOperationException>().WithMessage(message);
    }

    /// <summary>
    /// The text of each kind of operand, and of the instructions that the emitter writes on its own.
    /// </summary>
    [TestMethod]
    public void WritesEveryKindOfOperand()
    {
        // the code would not verify
        SnapshotAssert.MatchListing("IlasmSink.operands", Write(il =>
        {
            il.EmitLdarg(5);
            il.EmitLdarg(300);
            il.EmitLdc_I4(5);
            il.EmitLdc_I8(-12345678901L);
            il.EmitUnaligned(1);
            il.Emit(OpCodes.Ldind_I4);
            il.Emit(OpCodes.Ldstr, "a \"quoted\" \\ string\u00e9\n");

            // negative zero, and a number and a NaN that .NET Framework writes differently
            il.EmitLdc_R4(BitConverter.ToSingle(BitConverter.GetBytes(0x7FC00001), 0));
            il.EmitLdc_R8(0.1);
            il.EmitLdc_R8(-0.0);

            il.Emit(OpCodes.Ldobj, s_int32);
            il.EmitCastclass(s_test);
            il.EmitCastclass(s_test.MakeArrayType());
            il.Emit(OpCodes.Ldsfld, new FakeClrField(s_exception, s_test, "__<>field"));
            il.Emit(OpCodes.Newobj, FakeClrMethod.Instance(s_void, s_test, ".ctor", s_int32.MakeByRefType()));
            il.Emit(OpCodes.Callvirt, FakeClrMethod.Instance(s_int32, s_object, "GetHashCode"));
            il.Emit(OpCodes.Call, FakeClrMethod.Static(FakeClrType.MethodParameter, FakeClrType.Class("List`1").MakeGenericType(s_int32), "generic").MakeGenericMethod(s_test));

            // the emitter's own operands, and a temporary local that a declared one follows
            il.EmitMemoryBarrier();
            il.EmitMonitorEnter();
            il.EmitMonitorExit();
            il.EmitNullCheck();
            il.EmitLdarg(1);
            il.EmitLdarg(1);
            il.Emit_lcmp();
            il.Emit(OpCodes.Stloc, il.DeclareLocal(s_object));
        }));
    }

    /// <summary>
    /// The text of exception blocks, scopes, labels and line numbers.
    /// </summary>
    [TestMethod]
    public void WritesBlocksLabelsAndLines()
    {
        // the code would not verify
        SnapshotAssert.MatchListing("IlasmSink.blocks", Write(il =>
        {
            var first = il.DefineLabel();
            var second = il.DefineLabel();
            il.SetLineNumber(10);
            il.EmitLdarg(0);
            il.EmitSwitch([second, first]);
            il.MarkLabel(first);
            il.EmitLdarg(0);
            il.EmitBrtrue(second);

            // a scope that ends in the middle of an exception block, as that of a variable of a try block does
            il.BeginScope();
            il.BeginExceptionBlock();
            il.SetLineNumber(11);
            il.EmitLdarg(1);
            il.Emit(OpCodes.Pop);
            il.EndScope();
            il.BeginCatchBlock(s_exception);
            il.Emit(OpCodes.Pop);
            il.EndExceptionBlock();

            il.BeginExceptionBlock();
            il.EmitTailCallPrevention();
            il.BeginFinallyBlock();
            il.Emit(OpCodes.Endfinally);
            il.EndExceptionBlock();

            il.BeginExceptionBlock();
            il.EmitClearStack();
            il.BeginFaultBlock();
            il.Emit(OpCodes.Endfinally);
            il.EndExceptionBlock();
            il.SetLineNumber(12);
            il.MarkLabel(second);
        }));
    }

    /// <summary>
    /// The name of a local in the debugging symbols is written as a comment, where the emitter gives it to the local.
    /// </summary>
    [TestMethod]
    public void WritesNamesOfLocals()
    {
        // a local can have a name in the whole method, and in more than one scope
        Write(il =>
        {
            var local = il.DeclareLocal(s_int32);
            il.SetLocalSymInfo(local, "x");
            il.BeginScope();
            il.SetLocalSymInfo(local, "y");
            il.EndScope();
            il.BeginScope();
            il.SetLocalSymInfo(local, "z");
            il.EndScope();
        }).Split('\n').Where(i => i.Contains("//")).Select(i => i.Trim()).Should().Equal(
            "// V_0 is x", "// begin scope", "// V_0 is y", "// end scope", "// begin scope", "// V_0 is z", "// end scope");
    }

    /// <summary>
    /// The sink throws an exception for code that an <see cref="ILGenerator"/> refuses, or encodes into broken IL.
    /// </summary>
    [TestMethod]
    public void RefusesBrokenCode()
    {
        Refuses("L0 is not marked.", il => il.EmitBr(il.DefineLabel()));
        Refuses("L0 is marked twice.", il =>
        {
            var label = il.DefineLabel();
            il.MarkLabel(label);
            il.Emit(OpCodes.Nop);
            il.MarkLabel(label);
        });
        Refuses("A handler begins outside an exception block.", il => il.BeginFinallyBlock());
        Refuses("An exception block has no handler.", il =>
        {
            il.BeginExceptionBlock();
            il.EndExceptionBlock();
        });
        Refuses("An exception block or a scope does not end.", il =>
        {
            il.BeginExceptionBlock();
            il.BeginFinallyBlock();
        });
        Refuses("An exception block or a scope does not end.", il => il.BeginScope());
        Refuses("A scope ends that did not begin.", il => il.EndScope());
        Refuses("x names a local that is not declared.", il => il.SetLocalSymInfo(il.AllocTempLocal(s_int32), "x"));
        Refuses("x names a local after the last scope.", il =>
        {
            il.BeginScope();
            il.EndScope();
            il.SetLocalSymInfo(il.DeclareLocal(s_int32), "x");
        });
        Refuses("call does not take the operand int32.", il => il.Emit(OpCodes.Call, s_int32));
        Refuses("castclass has no operand.", il => il.Emit(OpCodes.Castclass, (FakeClrType)null));
        Refuses("call has no operand.", il => il.Emit(OpCodes.Call, (FakeClrMethod)null));
        Refuses("ldsfld has no operand.", il => il.Emit(OpCodes.Ldsfld, (FakeClrField)null));
    }

    /// <summary>
    /// The code of an emitter can be written once. A second time throws an exception.
    /// </summary>
    [TestMethod]
    public void EmitterIsReplayedOnce()
    {
        var il = new FakeCodeEmitter();
        il.Emit(OpCodes.Ret);
        var method = FakeClrMethod.Static(s_void, s_test, "method");
        IlasmSink.Write(method, il).Should().Be(".method static void Test::method()\n{\n  ret\n}\n");
        FluentActions.Invoking(() => IlasmSink.Write(method, il)).Should().ThrowExactly<InvalidOperationException>();
    }

}
