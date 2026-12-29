using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// How <see cref="CilVariables{TContext, TJvmType}"/> makes the variables of the CIL from the stores of the Java code.
/// </summary>
[TestClass]
public sealed class IsolatedCilVariablesTests : IDisposable
{

    readonly FakeTables _tables = new();
    readonly VerificationTypeSystem<FakeAnalyzerContext, FakeType> _types;
    readonly CilVariables<FakeAnalyzerContext, FakeType> _variables;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public IsolatedCilVariablesTests()
    {
        _types = new(new(_tables, ClassFormatVersion.Java5));
        _variables = new(_types);
        _variables.Clear();
    }

    /// <summary>
    /// Returns the rented arrays to the pool.
    /// </summary>
    public void Dispose() => _variables.Dispose();

    /// <summary>
    /// Two stores into the same local variable of the Java code are two variables. Where their paths meet they become one, with the class that both
    /// objects have in common.
    /// </summary>
    [TestMethod]
    public void VariablesBecomeOneAtMergePoint()
    {
        var x = new VariableOrigin(VariableOriginKind.LocalVariable, 1);
        var shape = _tables.AddClass("Shape");
        var circle = _variables.AddWithValue(x, _types.GetVerificationType(_tables.AddClass("Circle", shape)));
        var square = _variables.AddWithValue(x, _types.GetVerificationType(_tables.AddClass("Square", shape)));

        _variables.Merge(circle, square, _types.GetVerificationType(shape));

        var infos = _variables.ToArray();
        infos[circle.Number].Type.Type.Should().Be(shape);
        infos[square.Number].Should().Be(infos[circle.Number]);
    }

    /// <summary>
    /// A variable that becomes one with a parameter stays in the argument.
    /// </summary>
    [TestMethod]
    public void ParameterStaysArgument()
    {
        var parameter = _variables.AddParameter(_types.Int, localIndex: 0);
        var other = _variables.AddWithValue(new(VariableOriginKind.LocalVariable, 0), _types.Int);

        _variables.Unite(other, parameter, _types.Int);

        _variables.ToArray()[other.Number].ArgumentIndex.Should().Be(0);
    }

    /// <summary>
    /// <c>x = new A(); use(x); x = null;</c>. Nothing loads x any more, so the null needs no variable of its own. It goes where the object still is, so that
    /// the garbage collector can free that.
    /// </summary>
    [TestMethod]
    public void NullReplacesObject()
    {
        var x = new VariableOrigin(VariableOriginKind.LocalVariable, 1);
        var used = _variables.AddWithValue(x, _types.GetVerificationType(_tables.AddClass("A")));
        _variables.AddLoad(used);
        var cleared = _variables.AddWithValue(x, _types.Null, previous: used);

        var infos = _variables.ToArray();
        infos[used.Number].VariableToClear.Should().Be(CilVariable.None);
        infos[cleared.Number].VariableToClear.Should().Be(used);
    }

}
