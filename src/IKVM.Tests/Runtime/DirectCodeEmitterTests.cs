using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;

using FluentAssertions;

using IKVM.Attributes;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests the emitter that writes straight into a method.
/// </summary>
[TestClass]
public class DirectCodeEmitterTests
{

    /// <summary>
    /// Creates a static method whose code is written with the emitter.
    /// </summary>
    /// <param name="returnType"></param>
    /// <param name="parameterType"></param>
    /// <param name="write"></param>
    /// <returns></returns>
    static MethodInfo Create(Type returnType, Type parameterType, Action<CodeEmitter> write)
    {
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(nameof(DirectCodeEmitterTests)), AssemblyBuilderAccess.Run);
        var type = assembly.DefineDynamicModule(nameof(DirectCodeEmitterTests)).DefineType("Written", TypeAttributes.Public);
        var il = JVM.Context.CodeEmitterFactory.CreateDirect(type.DefineMethod("m", MethodAttributes.Public | MethodAttributes.Static, returnType, [parameterType]), isOptimized: true);
        write(il);
        il.DoEmit();
        return type.CreateType().GetMethod("m");
    }

    /// <summary>
    /// Gets the names of the instructions of a method, separated by blanks.
    /// </summary>
    /// <param name="method"></param>
    /// <returns></returns>
    static string GetInstructions(MethodInfo method)
    {
        var lines = ILFormatter.Format(method, method.DeclaringType, _ => -1).Split('\n');
        return string.Join(" ", lines.Where(line => line.StartsWith("IL_")).Select(line => line.Split(' ')[1]));
    }

    /// <summary>
    /// A method that returns a value type of .NET boxes the result, and the next one unboxes it to call a method.
    /// </summary>
    [TestMethod]
    public void ValueIsNotBoxedIfOnlyItsAddressIsNeeded()
    {
        var method = Create(typeof(long), typeof(TimeSpan), il =>
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Box, typeof(TimeSpan));
            il.Emit(OpCodes.Unbox, typeof(TimeSpan));
            il.Emit(OpCodes.Call, typeof(TimeSpan).GetProperty(nameof(TimeSpan.Ticks)).GetMethod);
            il.Emit(OpCodes.Ret);
        });

        GetInstructions(method).Should().Be("ldarg.0 stloc.0 ldloca.s call ret");
        method.Invoke(null, [TimeSpan.FromTicks(5)]).Should().Be(5L);
    }

    /// <summary>
    /// A value that is only passed on doesn't have to be an object in between.
    /// </summary>
    [TestMethod]
    public void ValueIsNotBoxedIfItIsPassedOn()
    {
        var method = Create(typeof(TimeSpan), typeof(TimeSpan), il =>
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Box, typeof(TimeSpan));
            il.EmitUnboxSpecial(typeof(TimeSpan));
            il.Emit(OpCodes.Ret);
        });

        GetInstructions(method).Should().Be("ldarg.0 ret");
        method.Invoke(null, [TimeSpan.FromTicks(5)]).Should().Be(TimeSpan.FromTicks(5));
    }

    /// <summary>
    /// A value is boxed before anything else happens with it.
    /// </summary>
    [TestMethod]
    public void ValueIsBoxedBeforeNextInstruction()
    {
        var method = Create(typeof(object), typeof(int), il =>
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Box, typeof(int));
            il.Emit(OpCodes.Ret);
        });

        GetInstructions(method).Should().Be("ldarg.0 box ret");
        method.Invoke(null, [5]).Should().Be(5);
    }

    /// <summary>
    /// A value is boxed before it is unboxed as another type.
    /// </summary>
    [TestMethod]
    public void ValueIsBoxedIfAnotherTypeIsUnboxed()
    {
        var method = Create(typeof(uint), typeof(int), il =>
        {
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Box, typeof(int));
            il.Emit(OpCodes.Unbox, typeof(uint));
            il.Emit(OpCodes.Ldobj, typeof(uint));
            il.Emit(OpCodes.Ret);
        });

        GetInstructions(method).Should().Be("ldarg.0 box unbox ldobj ret");
    }

    /// <summary>
    /// Code that comes from elsewhere has an object on the stack, so the value has to be boxed before the label.
    /// </summary>
    [TestMethod]
    public void ValueIsBoxedBeforeLabel()
    {
        var method = Create(typeof(object), typeof(int), il =>
        {
            var isZero = il.DefineLabel();
            var end = il.DefineLabel();
            il.Emit(OpCodes.Ldarg_0);
            il.EmitBrfalse(isZero);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Box, typeof(int));
            il.EmitBr(end);
            il.MarkLabel(isZero);
            il.EmitLdc_R8(0.5);
            il.Emit(OpCodes.Box, typeof(double));
            il.MarkLabel(end);
            il.Emit(OpCodes.Ret);
        });

        method.Invoke(null, [0]).Should().Be(0.5);
        method.Invoke(null, [5]).Should().Be(5);
    }

    /// <summary>
    /// Null becomes the default value of a value type.
    /// </summary>
    [TestMethod]
    public void NullIsUnboxedAsDefaultValue()
    {
        var method = Create(typeof(int), typeof(object), il =>
        {
            il.Emit(OpCodes.Ldarg_0);
            il.EmitUnboxSpecial(typeof(int));
            il.Emit(OpCodes.Ret);
        });

        method.Invoke(null, [5]).Should().Be(5);
        method.Invoke(null, [null]).Should().Be(0);
    }

    /// <summary>
    /// A body of map.xml can end with an exception block that is never left. .NET rejects a method whose last branch leads to its end.
    /// </summary>
    [TestMethod]
    public void MethodCanEndWithExceptionBlock()
    {
        var method = Create(typeof(void), typeof(Exception), il =>
        {
            il.BeginExceptionBlock();
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Throw);
            il.BeginCatchBlock(typeof(Exception));
            il.Emit(OpCodes.Throw);
            il.EndExceptionBlock();
        });

        method.Invoking(m => m.Invoke(null, [new TimeoutException()])).Should().Throw<TargetInvocationException>().WithInnerException<TimeoutException>();
    }

    /// <summary>
    /// Nothing is added to a method that goes on after its last exception block.
    /// </summary>
    [TestMethod]
    public void NothingFollowsReturn()
    {
        var method = Create(typeof(void), typeof(int), il =>
        {
            il.BeginExceptionBlock();
            il.BeginCatchBlock(typeof(Exception));
            il.Emit(OpCodes.Pop);
            il.EndExceptionBlock();
            il.Emit(OpCodes.Ret);
        });

        GetInstructions(method).Should().Be("leave pop leave ret");
    }

    /// <summary>
    /// A conditional branch leads to the next instruction, and two exception blocks begin there. Without the nop, the JIT of .NET 9 to 11 would end the process.
    /// </summary>
    [TestMethod]
    public void NopAfterBranchToNextInstruction()
    {
        var method = Create(typeof(int), typeof(int), il =>
        {
            var next = il.DefineLabel();
            il.Emit(OpCodes.Ldarg_0);
            il.EmitBrtrue(next);
            il.MarkLabel(next);
            WriteTwoExceptionBlocks(il);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ret);
        });

        GetInstructions(method).Should().StartWith("ldarg.0 brtrue nop nop ");
        method.Invoke(null, [5]).Should().Be(5);
    }

    /// <summary>
    /// The nop isn't needed if the branch skips something, or if it leads elsewhere.
    /// </summary>
    [TestMethod]
    public void NoNopAfterOtherBranches()
    {
        var method = Create(typeof(int), typeof(int), il =>
        {
            var next = il.DefineLabel();
            var other = il.DefineLabel();
            var end = il.DefineLabel();
            il.Emit(OpCodes.Ldarg_0);
            il.EmitBrtrue(end);
            il.MarkLabel(other);
            il.Emit(OpCodes.Ldarg_0);
            il.EmitBrtrue(next);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ret);
            il.MarkLabel(next);
            il.EmitBr(end);
            il.MarkLabel(end);
            il.Emit(OpCodes.Ldarg_0);
            il.Emit(OpCodes.Ret);
        });

        GetInstructions(method).Should().Be("ldarg.0 brtrue ldarg.0 brtrue ldarg.0 ret br ldarg.0 ret");
    }

    /// <summary>
    /// Writes an exception block that begins with another one. The inner one contains a nop.
    /// </summary>
    /// <param name="il"></param>
    static void WriteTwoExceptionBlocks(CodeEmitter il)
    {
        il.BeginExceptionBlock();
        il.BeginExceptionBlock();
        il.Emit(OpCodes.Nop);
        il.BeginCatchBlock(typeof(FormatException));
        il.Emit(OpCodes.Pop);
        il.EndExceptionBlock();
        il.BeginCatchBlock(typeof(TimeoutException));
        il.Emit(OpCodes.Pop);
        il.EndExceptionBlock();
    }

    /// <summary>
    /// An instruction whose line is unknown doesn't get the line of the one before it. Line 0 is a line like any other.
    /// </summary>
    [TestMethod]
    public void UnknownLineIsRecorded()
    {
        byte[] table = null;
        Create(typeof(void), typeof(int), il =>
        {
            il.Emit(OpCodes.Nop);
            il.SetLineNumber(5);
            il.Emit(OpCodes.Nop);
            il.SetLineNumber(-1);
            il.Emit(OpCodes.Nop);
            il.SetLineNumber(0);
            il.Emit(OpCodes.Ret);
            table = il.GetLineNumberTable();
        });

        var lines = new LineNumberTableAttribute(table);
        lines.GetLineNumber(0).Should().Be(-1);
        lines.GetLineNumber(1).Should().Be(5);
        lines.GetLineNumber(2).Should().Be(-1);
        lines.GetLineNumber(3).Should().Be(0);
    }

    /// <summary>
    /// The conversions of a method share one local variable for each type.
    /// </summary>
    [TestMethod]
    public void ConversionsShareLocalVariables()
    {
        Create(typeof(void), typeof(int), il =>
        {
            var first = il.DeclareConversionLocal(typeof(int));
            il.DeclareConversionLocal(typeof(int)).Should().BeSameAs(first);
            il.DeclareConversionLocal(typeof(long)).Should().NotBeSameAs(first);
            il.Emit(OpCodes.Ret);
        });
    }

}
