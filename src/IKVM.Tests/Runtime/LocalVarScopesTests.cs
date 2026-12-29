using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection.Emit;

using FluentAssertions;

using IKVM.CoreLib.Tests.Linking;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

using LocalVar = LocalVar<TestJavaType>;
using LocalVarRange = LocalVarRange<TestJavaType>;
using LocalVarScopes = LocalVarScopes<TestJavaType, FakeClrType, FakeClrField, FakeClrMethod>;

/// <summary>
/// Tests for <see cref="LocalVarScopes"/>, which nests the scopes of variables whose ranges need not be nested.
/// </summary>
[TestClass]
public class LocalVarScopesTests
{

    /// <summary>
    /// Emits instructions, each of which loads its own index, and gets the code in short: '{' and '}' for a scope, the index
    /// for an instruction, and the name for a variable, which stands where its scope ends.
    /// </summary>
    /// <param name="ranges">The variables with the first instruction of their range and the one after the last.</param>
    /// <param name="indexes">The instructions, in the order in which they are emitted. A negative number stands for code that is
    /// emitted before the instruction of that index.</param>
    static string Emit((string Name, int Start, int End)[] ranges, params int[] indexes)
    {
        var il = new FakeCodeEmitter();
        var locals = ranges.Select(i => i.Name).Distinct().ToDictionary(i => i, i => new LocalVar() { builder = il.DeclareLocal(FakeClrType.BuiltIn("System.Int32")) });
        var scopes = new LocalVarScopes(il, ranges.Select(i => new LocalVarRange(i.Name, locals[i.Name], i.Start, i.End)));

        foreach (var index in indexes)
        {
            if (index < 0)
                scopes.Leave(-index);
            else
                scopes.Enter(index);

            il.EmitLdc_I4(index);
        }

        scopes.Close();
        il.Emit(OpCodes.Ret);

        var words = new List<string>();
        foreach (var line in IlasmSink.Write(FakeClrMethod.Static(FakeClrType.BuiltIn("System.Void"), FakeClrType.Class("Test"), "m"), il).Split('\n').Select(i => i.Trim()))
        {
            if (line == "// begin scope")
                words.Add("{");
            else if (line == "// end scope")
                words.Add("}");
            else if (line.StartsWith("//") || line.StartsWith("ldc.i4"))
                words.Add(line.Split(' ').Last());
        }

        return string.Join(" ", words);
    }

    /// <summary>
    /// Variables whose ranges are nested, or follow one another, have one scope each.
    /// </summary>
    [TestMethod]
    public void NestedRangesHaveOneScopeEach()
    {
        Emit([("x", 1, 6), ("y", 2, 4), ("z", 4, 6)], 0, 1, 2, 3, 4, 5, 6).Should().Be("0 { 1 { 2 3 y } { 4 5 z } x } 6");
    }

    /// <summary>
    /// A variable that comes into scope within the scope of another one, and stays longer, has a second scope from
    /// where the other one ends.
    /// </summary>
    [TestMethod]
    public void RangeThatEndsLaterThanTheOneAroundItIsSplit()
    {
        Emit([("x", 1, 4), ("y", 2, 6)], 0, 1, 2, 3, 4, 5, 6).Should().Be("0 { 1 { 2 3 y } x } { 4 5 y } 6");

        // all scopes in the one that ends are closed, and the ones that are opened again are nested by where they end
        Emit([("x", 1, 4), ("y", 2, 6), ("z", 3, 7)], 1, 2, 3, 4, 5, 6).Should().Be("{ 1 { 2 { 3 z } y } x } { { 4 5 y } 6 z }");
    }

    /// <summary>
    /// Of the variables that come into scope at the same instruction, the one that stays longest has the outermost
    /// scope, so that none needs a second one.
    /// </summary>
    [TestMethod]
    public void RangeThatEndsLastIsOutermost()
    {
        Emit([("x", 1, 3), ("y", 1, 5), ("z", 1, 4)], 1, 2, 3, 4, 5).Should().Be("{ { { 1 2 x } 3 z } 4 y } 5");
    }

    /// <summary>
    /// A variable that has more than one range has a scope for each.
    /// </summary>
    [TestMethod]
    public void VariableHasScopeForEveryRange()
    {
        Emit([("x", 1, 3), ("x", 5, 6)], 0, 1, 2, 3, 4, 5, 6).Should().Be("0 { 1 2 x } 3 4 { 5 x } 6");
    }

    /// <summary>
    /// The handler of a fault block, here the instructions 6 and 7, is emitted at the end of the block, and for every block
    /// that it handles, here from 1 to 3 and from 3 to 5. x is in scope in both blocks, y in the first one and the handler, and
    /// z in the handler only.
    /// </summary>
    [TestMethod]
    public void ScopesFollowHandlers()
    {
        Emit([("x", 1, 5), ("y", 2, 3), ("y", 6, 8), ("z", 7, 8)], 0, 1, 2, -3, 6, 7, -3, 3, 4, -5, 6, 7, -5, 5).Should().Be(
            "0 { 1 { 2 y } -3 x } { 6 { 7 z } y } -3 { 3 4 x } -5 { 6 { 7 z } y } -5 5");

        // two blocks that end at the same instruction, so that the handler is emitted twice in a row
        Emit([("x", 6, 8)], 1, 2, -3, 6, 7, -3, 6, 7, -3, 3).Should().Be("1 2 -3 { 6 7 x } -3 { 6 7 x } -3 3");
    }

    /// <summary>
    /// Code that belongs to no instruction is not in the scope of a variable that starts after it.
    /// </summary>
    [TestMethod]
    public void LeavingOpensNoScope()
    {
        Emit([("x", 0, 3), ("y", 2, 4)], 0, 1, -2, 2, -3, 3).Should().Be("{ 0 1 -2 { 2 y } x } -3 { 3 y }");
    }

    /// <summary>
    /// Whatever the ranges and the order of the instructions, each instruction is in the scopes of exactly the variables that
    /// are in scope there. Tries every three ranges of four instructions in every order.
    /// </summary>
    [TestMethod]
    public void InstructionsAreInScopesOfTheirVariables()
    {
        var all = Enumerable.Range(0, 4).SelectMany(s => Enumerable.Range(s + 1, 4 - s).Select(e => (Start: s, End: e))).ToArray();
        var orders = Enumerable.Range(0, 256).Select(i => new[] { i & 3, i >> 2 & 3, i >> 4 & 3, i >> 6 & 3 }).Where(i => i.Distinct().Count() == 4).ToArray();

        foreach (var x in all)
            foreach (var y in all)
                foreach (var z in all)
                    foreach (var order in orders)
                    {
                        var ranges = new[] { ("x", x.Start, x.End), ("y", y.Start, y.End), ("z", z.Start, z.End) };
                        var code = Emit(ranges, order);
                        var expected = order.Select(i => i + ":" + string.Concat(ranges.Where(r => r.Item2 <= i && i < r.Item3).Select(r => r.Item1)));
                        if (GetVariables(code).SequenceEqual(expected) == false)
                            Assert.Fail($"{code} is wrong for {string.Join(" ", ranges)}.");
                    }
    }

    /// <summary>
    /// Gets each instruction of the code with the variables of the scopes that it is in, such as '3:xy'.
    /// </summary>
    static IEnumerable<string> GetVariables(string code)
    {
        // a scope names its variable at its end, so the code is read backwards
        var scopes = new Stack<string>();
        var instructions = new List<string>();
        foreach (var word in Enumerable.Reverse(code.Split(' ')))
        {
            if (word == "}")
                scopes.Push("");
            else if (word == "{")
                scopes.Pop();
            else if (char.IsLetter(word[0]))
                scopes.Push(scopes.Pop() + word);
            else
                instructions.Add(word + ":" + string.Concat(scopes.SelectMany(i => i).OrderBy(i => i)));
        }

        return Enumerable.Reverse(instructions);
    }

}
