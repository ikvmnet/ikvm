using System;
using System.Linq;

using FluentAssertions;

using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// tableswitch and lookupswitch.
/// </summary>
[TestClass]
public class SwitchTests : CompilerTestBase
{

    /// <summary>
    /// Numbers without a case lead to the default target.
    /// </summary>
    [TestMethod]
    public void JumpTableWithGap()
    {
        Compile("(I)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var no = code.DefineLabel();

            code.Iload0().LookupSwitch(no, [(10, a), (11, b), (12, a), (14, b)]);
            code.MarkLabel(a);
            code.Iconst1().Ireturn();
            code.MarkLabel(b);
            code.Iconst2().Ireturn();
            code.MarkLabel(no);
            code.Iconst0().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 10",
            "sub",
            "switch (L0, L1, L0, L2, L1)",
            "br L2",
            "L0:",
            "ldc.i4 1",
            "ret",
            "L1:",
            "ldc.i4 2",
            "ret",
            "L2:",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// Up to three keys are compared one after the other.
    /// </summary>
    [TestMethod]
    public void FewKeysFarApart()
    {
        Compile("(I)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var no = code.DefineLabel();

            code.Iload0().LookupSwitch(no, [(-5, a), (1000, b)]);
            code.MarkLabel(a);
            code.Iconst1().Ireturn();
            code.MarkLabel(b);
            code.Iconst2().Ireturn();
            code.MarkLabel(no);
            code.Iconst0().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "ldloc 0",
            "ldc.i4 -5",
            "beq L0",
            "ldloc 0",
            "ldc.i4 1000",
            "beq L1",
            "br L2",
            "L0:",
            "ldc.i4 1",
            "ret",
            "L1:",
            "ldc.i4 2",
            "ret",
            "L2:",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// Four keys that lie together are enough for a jump table.
    /// </summary>
    [TestMethod]
    public void FourKeysGetJumpTable()
    {
        Compile("(I)V", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload0().TableSwitch(b, 1, [a, a, b]);
            code.MarkLabel(a);
            code.Iload0().TableSwitch(b, 1, [a, a, a, b]);
            code.MarkLabel(b);
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "ldloc 0",
            "ldc.i4 1",
            "beq L0",
            "ldloc 0",
            "ldc.i4 2",
            "beq L0",
            "ldloc 0",
            "ldc.i4 3",
            "beq L1",
            "br L1",
            "L0:",
            "ldarg 0",
            "ldc.i4 1",
            "sub",
            "switch (L0, L0, L0, L1)",
            "br L1",
            "L1:",
            "ret");
    }

    /// <summary>
    /// It is only a branch, and may be the end of the code.
    /// </summary>
    [TestMethod]
    public void SwitchWithoutCases()
    {
        var method = Compile("(I)I", code =>
        {
            var r = code.DefineLabel();
            var s = code.DefineLabel();

            code.Goto(s);
            code.MarkLabel(r);
            code.Iload0().Ireturn();
            code.MarkLabel(s);
            code.Iinc(0, 1);
            code.Iload0().LookupSwitch(r, []);
        }).CreateDelegate<Func<int, int>>();
        method(5).Should().Be(6);
    }

    /// <summary>
    /// Many keys that don't lie together are divided until a jump table or comparisons are possible.
    /// </summary>
    [TestMethod]
    public void KeysAreDividedIntoHalves()
    {
        var method = Compile("(I)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.Iload0().LookupSwitch(d, [(-5, a), (1, b), (2, c), (3, b), (5, c), (1000000, a)]);
            code.MarkLabel(a);
            code.Iconst1().Ireturn();
            code.MarkLabel(b);
            code.Iconst2().Ireturn();
            code.MarkLabel(c);
            code.Iconst3().Ireturn();
            code.MarkLabel(d);
            code.Iconst4().Ireturn();
        }).CreateDelegate<Func<int, int>>();
        method(-5).Should().Be(1);
        method(-6).Should().Be(4);
        method(0).Should().Be(4);
        method(1).Should().Be(2);
        method(2).Should().Be(3);
        method(3).Should().Be(2);
        method(4).Should().Be(4);
        method(5).Should().Be(3);
        method(6).Should().Be(4);
        method(1000000).Should().Be(1);
        method(int.MaxValue).Should().Be(4);
        method(int.MinValue).Should().Be(4);
    }

    /// <summary>
    /// The jump table of .NET begins with 0.
    /// </summary>
    [TestMethod]
    public void NegativeKeys()
    {
        var method = Compile("(I)I", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.Iload0().TableSwitch(d, -2, [a, b, c, a]);
            code.MarkLabel(a);
            code.Iconst1().Ireturn();
            code.MarkLabel(b);
            code.Iconst2().Ireturn();
            code.MarkLabel(c);
            code.Iconst3().Ireturn();
            code.MarkLabel(d);
            code.Iconst4().Ireturn();
        }).CreateDelegate<Func<int, int>>();
        method(-3).Should().Be(4);
        method(-2).Should().Be(1);
        method(-1).Should().Be(2);
        method(0).Should().Be(3);
        method(1).Should().Be(1);
        method(2).Should().Be(4);
    }

    /// <summary>
    /// What follows the table in the code belongs to the next instruction.
    /// </summary>
    [TestMethod]
    public void CodeAfterSwitch()
    {
        Compile("(I)I", code =>
        {
            var c = code.DefineLabel();
            var b = code.DefineLabel();

            code.Jsr(b);
            code.Iload0().TableSwitch(c, 0, [c]);
            code.MarkLabel(c);
            code.Nop();
            code.Nop();
            code.Nop();
            code.Iload0().Ineg().Ireturn();
            code.MarkLabel(b);
            code.Astore1();
            code.Iinc(0, 1);
            code.Ret(1);
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "starg 0",
            "ldarg 0",
            "stloc 0",
            "ldloc 0",
            "ldc.i4 0",
            "beq L0",
            "br L0",
            "L0:",
            "ldarg 0",
            "neg",
            "ret");
    }

    /// <summary>
    /// If at least half of the numbers between the lowest and the highest key are keys, a jump table is better than a search.
    /// </summary>
    /// <param name="lastKey">The highest key. The others are 0, 2 and 4.</param>
    /// <param name="hasJumpTable"></param>
    [TestMethod]
    [DataRow(7, true)]
    [DataRow(8, false)]
    public void KeysForJumpTable(int lastKey, bool hasJumpTable)
    {
        Compile("(I)V", code =>
        {
            var match = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().LookupSwitch(end, [(0, match), (2, match), (4, match), (lastKey, match)]);
            code.MarkLabel(match).InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(end).Return();
        }).Cil.Any(i => i.StartsWith("switch")).Should().Be(hasJumpTable);
    }

    /// <summary>
    /// 3000 consecutive keys.
    /// </summary>
    [TestMethod]
    public void ManyKeys()
    {
        var method = Compile("(I)I", code =>
        {
            var even = code.DefineLabel();
            var odd = code.DefineLabel();
            var other = code.DefineLabel();

            code.Iload0().TableSwitch(other, 0, Enumerable.Range(0, 3000).Select(i => i % 2 == 0 ? even : odd).ToArray());
            code.MarkLabel(even).Iconst2().Ireturn();
            code.MarkLabel(odd).Iconst1().Ireturn();
            code.MarkLabel(other).Iconst0().Ireturn();
        }).CreateDelegate<Func<int, int>>();

        method(0).Should().Be(2);
        method(2999).Should().Be(1);
        method(3000).Should().Be(0);
        method(-1).Should().Be(0);
    }

    /// <summary>
    /// Every number leads to the target of its own key, or to the default target. These keys need comparisons, a jump table, and both.
    /// </summary>
    /// <param name="keys"></param>
    [TestMethod]
    [DataRow(new[] { 5 })]
    [DataRow(new[] { -1, 0, 1 })]
    [DataRow(new[] { int.MinValue, int.MaxValue })]
    [DataRow(new[] { int.MinValue, -1, 0, 1, 2, 3, 4, 1000, 2000, 3000, int.MaxValue })]
    [DataRow(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 1001, 1002, 1003, 1004, 1005, 1006, 1007, 1008 })]
    public void EveryKeyHasItsTarget(int[] keys)
    {
        var method = Compile("(I)I", code =>
        {
            var other = code.DefineLabel();
            var targets = keys.Select(_ => code.DefineLabel()).ToArray();

            code.Iload0().LookupSwitch(other, keys.Select((key, i) => (key, targets[i])).ToArray());
            for (var i = 0; i < keys.Length; i++)
                code.MarkLabel(targets[i]).Bipush((sbyte)i).Ireturn();

            code.MarkLabel(other).IconstM1().Ireturn();
        }).CreateDelegate<Func<int, int>>();

        for (var i = 0; i < keys.Length; i++)
        {
            method(keys[i]).Should().Be(i);
            foreach (var neighbor in new[] { unchecked(keys[i] - 1), unchecked(keys[i] + 1) })
                method(neighbor).Should().Be(Array.IndexOf(keys, neighbor));
        }
    }

    /// <summary>
    /// A switch can't leave a try block, so every target outside of it gets one branch that does. Two keys have the same target.
    /// </summary>
    [TestMethod]
    public void SwitchLeavesTryBlock()
    {
        Compile("(I)I", (code, tables) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var first = code.DefineLabel();
            var second = code.DefineLabel();
            var handler = code.DefineLabel();

            code.MarkLabel(start).InvokeStatic(Method("Lib", "work", "()V")).Iload0();
            code.TableSwitch(second, 0, [first, first, second]);
            code.MarkLabel(end).MarkLabel(first).Iconst1().Ireturn();
            code.MarkLabel(second).Iconst2().Ireturn();
            code.MarkLabel(handler).Pop().IconstM1().Ireturn();
            tables.Catch(start, end, handler);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "ldarg 0",
            "stloc 0",
            "ldloc 0",
            "ldc.i4 0",
            "beq L0",
            "ldloc 0",
            "ldc.i4 1",
            "beq L0",
            "ldloc 0",
            "ldc.i4 2",
            "beq L1",
            "br L1",
            "L1:",
            "leave L2",
            "L0:",
            "leave L3",
            "catch Exception",
            "ldc.i4 2",
            "call MapException<Exception>",
            "pop",
            "leave L4",
            "end",
            "L3:",
            "ldc.i4 1",
            "ret",
            "L2:",
            "ldc.i4 2",
            "ret",
            "L4:",
            "ldc.i4 -1",
            "ret");
    }

    /// <summary>
    /// Two targets are loops with a value on the stack, which gets there in a variable. The first one directly follows the switch.
    /// </summary>
    [TestMethod]
    public void SwitchToNextLoop()
    {
        var method = Compile("(III)I", code =>
        {
            var first = code.DefineLabel();
            var second = code.DefineLabel();
            var other = code.DefineLabel();

            code.Iload0().Iload1().TableSwitch(other, 0, [first, second]);
            code.MarkLabel(first).Bipush(10).Iadd().Iinc(2, -1).Iload2().Ifgt(first).Ireturn();
            code.MarkLabel(second).Bipush(100).Iadd().Iinc(2, -1).Iload2().Ifgt(second).Ireturn();
            code.MarkLabel(other).Ireturn();
        }).CreateDelegate<Func<int, int, int, int>>();

        method(1, 0, 2).Should().Be(21);
        method(1, 1, 2).Should().Be(201);
        method(1, 2, 2).Should().Be(1);
    }

}
