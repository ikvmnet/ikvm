using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

using MethodAnalyzer = MethodAnalyzer<FakeAnalyzerContext, FakeClassMethod, FakeType, FakeField, FakeMethod>;

/// <summary>
/// The analyzer on its own. The code is put together by hand, and the types, fields and methods are only numbers of rows in
/// <see cref="FakeTables"/>: there is no class file, no runtime, and no object for a type.
/// </summary>
[TestClass]
public class IsolatedAnalyzerTests
{

    readonly FakeTables _tables = new();

    /// <summary>
    /// Analyzes a method of a class.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="method"></param>
    /// <param name="version">Without a version it is one whose class files don't declare the types at merge points.</param>
    /// <returns></returns>
    MethodAnalysis<FakeType> Analyze(JvmCode code, FakeClassMethod method, ClassFormatVersion? version = null)
    {
        var analyzer = new MethodAnalyzer(new(_tables, version ?? ClassFormatVersion.Java5));
        return analyzer.Analyze(code, method);
    }

    /// <summary>
    /// Lists the types on the operand stack before each instruction, beginning with the bottom of the stack.
    /// </summary>
    /// <param name="analysis"></param>
    /// <returns></returns>
    string[] GetStacks(MethodAnalysis<FakeType> analysis)
    {
        return Enumerable.Range(0, analysis.Code.Count).Select(getStack).ToArray();

        string getStack(int index)
        {
            var stack = analysis.GetIncomingStack(index);
            return string.Join(" ", Enumerable.Range(0, stack.Count).Reverse().Select(i => GetName(stack[i].Type)));
        }
    }

    /// <summary>
    /// Many entries of the exception table have the same handler. So the local variables are merged into it many times, and again after each store.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    public void TooManyMergedLocalVariablesFail()
    {
        const int StoreCount = 20, EntryCount = 65535, LocalCount = 65535, End = 2 + 2 * StoreCount;

        var code = new TestCode().AddInt32(1).AddLocal(OpCode.Istore, LocalCount - 1);
        for (var i = 0; i < StoreCount; i++)
            code.AddInt32(1).AddLocal(OpCode.Istore, 0);

        code.Add(OpCode.Return).Add(OpCode.Pop, OpCode.Return);
        for (var i = 0; i < EntryCount; i++)
            code.Catch(2, End, End + 1);

        FluentActions.Invoking(() => Analyze(code.ToCode(), new() { ReturnType = _tables.Void, MaxLocals = LocalCount })).Should().Throw<BytecodeVerificationException>().WithMessage("Too many local variables at too many branch targets*");
    }

    /// <summary>
    /// Gets the name of the type of a value.
    /// </summary>
    /// <param name="type"></param>
    /// <returns></returns>
    string GetName(VerificationType<FakeType> type) => type.IsObject ? _tables[type.Type].Name : type.Kind.ToString();

    /// <summary>
    /// Creates the code of <c>return flag != 0 ? makeFirst() : makeSecond();</c>.
    /// </summary>
    /// <param name="first">The type of the result of the first method.</param>
    /// <param name="second">The type of the result of the second method.</param>
    /// <returns></returns>
    JvmCode CreateConditionalExpression(FakeType first, FakeType second) => new TestCode()
        .AddLocal(OpCode.Iload, 0)                                                                          // 0
        .AddBranch(OpCode.Ifeq, 4)                                                                          // 1
        .AddConstant(OpCode.InvokeStatic, _tables.AddMethod(_tables.CurrentClass, "makeFirst", first))      // 2
        .AddBranch(OpCode.Goto, 5)                                                                          // 3
        .AddConstant(OpCode.InvokeStatic, _tables.AddMethod(_tables.CurrentClass, "makeSecond", second))    // 4
        .Add(OpCode.Areturn)                                                                                // 5
        .ToCode();

    /// <summary>
    /// Where two paths meet, the value has the common superclass of what they bring.
    /// </summary>
    [TestMethod]
    public void InferredTypeAtMergePoint()
    {
        var a = _tables.AddClass("A");
        var code = CreateConditionalExpression(_tables.AddClass("B", a), _tables.AddClass("C", a));

        var analysis = Analyze(code, new() { MaxLocals = 1, ParameterTypes = [_tables.Int], ReturnType = a });

        GetStacks(analysis).Should().Equal("", "Int", "", "B", "", "A");
        analysis.GetMergePoint(5).IsDeclared.Should().BeFalse();
    }

    /// <summary>
    /// Since Java 6 the class file declares the types where two paths meet, and only has to be checked against them.
    /// </summary>
    [TestMethod]
    public void DeclaredTypeAtMergePoint()
    {
        var a = _tables.AddClass("A");
        var code = CreateConditionalExpression(_tables.AddClass("B", a), _tables.AddClass("C", a));

        // one frame without a value on the stack for the second call, and one with an A for the return directly after it
        byte[] frames = [0, 2, 4, StackMapTable.LastSameFrame + 1, (byte)VerificationTypeInfoKind.Object, 0, (byte)_tables.AddClassConstant(a).Slot];
        var analysis = Analyze(code, new() { MaxLocals = 1, ParameterTypes = [_tables.Int], ReturnType = a, StackMapTable = frames }, ClassFormatVersion.Java8);

        GetStacks(analysis).Should().Equal("", "Int", "", "B", "", "A");
        analysis.GetMergePoint(5).IsDeclared.Should().BeTrue();
    }

    /// <summary>
    /// An argument has another class than the parameter.
    /// </summary>
    [TestMethod]
    public void WrongArgumentFails()
    {
        var b = _tables.AddClass("B");
        var c = _tables.AddClass("C");
        var code = new TestCode().AddLocal(OpCode.Aload, 0).AddConstant(OpCode.InvokeStatic, _tables.AddMethod(_tables.CurrentClass, "use", _tables.Void, b)).Add(OpCode.Return).ToCode();

        FluentActions.Invoking(() => Analyze(code, new() { MaxLocals = 1, ParameterTypes = [c] })).Should().Throw<BytecodeVerificationException>().WithMessage("Bad type on operand stack: expected B, found C (offset 1)");
    }

    /// <summary>
    /// A class that can't be loaded can't be compared with another one, so the object has to be converted when it is used.
    /// </summary>
    [TestMethod]
    public void UnloadableClassIsConverted()
    {
        var known = _tables.AddClass("Known");
        var missing = _tables.AddUnloadableClass("Missing");
        var code = new TestCode().AddLocal(OpCode.Aload, 0).AddConstant(OpCode.InvokeStatic, _tables.AddMethod(_tables.CurrentClass, "use", _tables.Void, known)).Add(OpCode.Return).ToCode();

        var analysis = Analyze(code, new() { MaxLocals = 1, ParameterTypes = [missing] });

        analysis.GetConversions(1).Length.Should().Be(1);
    }

    /// <summary>
    /// <c>Object o = start(); do { use(flag ? circle() : square()); o = "text"; } while (flag);</c>. Whether the argument has to be checked has nothing to do
    /// with what is in the other local variable at first, although one of the types makes another walk over the loop necessary.
    /// </summary>
    /// <param name="startsWithNull"></param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void UncheckedTypeAtMergePointInLoop(bool startsWithNull)
    {
        var shape = _tables.AddHiddenClass("HiddenShape");
        var getText = _tables.AddMethod(_tables.CurrentClass, "getText", _tables.AddClass("Text"));
        var code = new TestCode();
        if (startsWithNull)
            code.Add(OpCode.AconstNull);
        else
            code.AddConstant(OpCode.InvokeStatic, getText);

        code.AddLocal(OpCode.Astore, 1)
            .AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifeq, 6)                                                                                    // 2
            .AddConstant(OpCode.InvokeStatic, _tables.AddMethod(_tables.CurrentClass, "createCircle", _tables.AddHiddenClass("HiddenCircle", shape)))    // 4
            .AddBranch(OpCode.Goto, 7)
            .AddConstant(OpCode.InvokeStatic, _tables.AddMethod(_tables.CurrentClass, "createSquare", _tables.AddHiddenClass("HiddenSquare", shape)))    // 6
            .AddConstant(OpCode.InvokeStatic, _tables.AddMethod(_tables.CurrentClass, "use", _tables.Void, shape))                                       // 7
            .AddConstant(OpCode.InvokeStatic, getText).AddLocal(OpCode.Astore, 1)                                                                   // 8
            .AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifne, 2)                                                                                    // 10
            .Add(OpCode.Return);

        var analysis = Analyze(code.ToCode(), new() { MaxLocals = 2, ParameterTypes = [_tables.Int] });

        analysis.GetConversions(7).Length.Should().Be(1);
    }

    /// <summary>
    /// The descriptor of a dynamic constant says what ldc pushes. A byte becomes an int, as everywhere on the operand stack.
    /// </summary>
    [TestMethod]
    public void TypeOfDynamicConstant()
    {
        var a = _tables.AddClass("A");
        var code = new TestCode()
            .AddUnresolvedConstant(_tables.AddDynamicConstant(_tables.Byte))    // 0
            .AddUnresolvedConstant(_tables.AddDynamicConstant(_tables.Long))    // 1
            .AddUnresolvedConstant(_tables.AddDynamicConstant(a))               // 2
            .Add(OpCode.Areturn)                                                // 3
            .ToCode();

        GetStacks(Analyze(code, new() { ReturnType = a })).Should().Equal("", "Int", "Int Long", "Int Long A");
    }

    /// <summary>
    /// The call of a constructor initializes every copy of the reference, also the one in a local variable.
    /// </summary>
    [TestMethod]
    public void ConstructorInitializesAllReferences()
    {
        var a = _tables.AddClass("A");
        var code = new TestCode()
            .AddConstant(OpCode.New, _tables.AddClassConstant(a))                               // 0
            .Add(OpCode.Dup)                                                                    // 1
            .AddLocal(OpCode.Astore, 0)                                                         // 2
            .AddConstant(OpCode.InvokeSpecial, _tables.AddMethod(a, "<init>", _tables.Void))    // 3
            .AddLocal(OpCode.Aload, 0)                                                          // 4
            .Add(OpCode.Areturn)                                                                // 5
            .ToCode();

        GetStacks(Analyze(code, new() { MaxLocals = 1, ReturnType = a })).Should().Equal("", "Uninitialized", "Uninitialized Uninitialized", "Uninitialized", "", "A");
    }

    /// <summary>
    /// An exception handler begins with the exception on the stack.
    /// </summary>
    [TestMethod]
    public void HandlerGetsException()
    {
        var failure = _tables.AddClass("Failure", _tables.Throwable);
        var code = new TestCode()
            .AddConstant(OpCode.InvokeStatic, _tables.AddMethod(_tables.CurrentClass, "work", _tables.Void))    // 0
            .Add(OpCode.Return)                                                                                 // 1
            .Add(OpCode.Athrow)                                                                                 // 2
            .Catch(0, 1, 2, _tables.AddClassConstant(failure))
            .ToCode();

        GetStacks(Analyze(code, new())).Should().Equal("", "", "Failure");
    }

    /// <summary>
    /// What an entry of the exception table catches is a field, or there is no such constant. IKVM refuses such a class file before, but the analyzer doesn't
    /// rely on that.
    /// </summary>
    [TestMethod]
    public void CatchTypeIsNoClass()
    {
        const byte MissingConstant = 200;

        foreach (var index in new[] { (byte)_tables.AddField(_tables.CurrentClass, "count", _tables.Int).Slot, MissingConstant })
        {
            var code = new TestCode().Add(OpCode.Return, OpCode.Athrow).ToCode();

            // an entry has four numbers of two bytes: start_pc, end_pc, handler_pc and catch_type
            byte[] exceptionTable = [0, 1, 0, 0, 0, 1, 0, 1, 0, index];
            FluentActions.Invoking(() => Analyze(code, new() { ExceptionTable = exceptionTable })).Should().Throw<MalformedAttributeException>().WithMessage($"Illegal exception table catch_type {index} (offset 1)");
        }
    }

    /// <summary>
    /// Without assertions, a goto takes the place of the condition before each of them. That is in the code of the result: the code that the
    /// analyzer got stays as it was.
    /// </summary>
    [TestMethod]
    public void GivenCodeDoesntChange()
    {
        _tables.AssertionStatusConstant = _tables.AddField(_tables.CurrentClass, "$assertionsDisabled", _tables.Boolean);
        var code = new TestCode().AddConstant(OpCode.GetStatic, _tables.AssertionStatusConstant).AddBranch(OpCode.Ifne, 3).Add(OpCode.Return, OpCode.Return).ToCode();

        var analysis = Analyze(code, new());

        TestCode.GetInstructions(analysis.Code).Should().Equal("Goto 3", "Ifne 3", "Return", "Return");
        analysis.States.ToArray().Select(i => i.IsReachable).Should().Equal(true, false, false, true, false);
        TestCode.GetInstructions(code).Should().Equal("GetStatic", "Ifne 3", "Return", "Return");
    }

    /// <summary>
    /// One analyzer verifies all methods of a class. What it has found out about one of them stays the same when it goes on with the next one.
    /// </summary>
    [TestMethod]
    public void ResultOutlivesNextMethod()
    {
        var a = _tables.AddClass("A");
        var first = CreateConditionalExpression(_tables.AddClass("B", a), _tables.AddClass("C", a));
        var second = new TestCode().AddLocal(OpCode.Iload, 0).AddLocal(OpCode.Iload, 1).Add(OpCode.Iadd, OpCode.Ireturn).ToCode();
        var analyzer = new MethodAnalyzer(new(_tables, ClassFormatVersion.Java5));

        var analysis = analyzer.Analyze(first, new() { MaxLocals = 1, ParameterTypes = [_tables.Int], ReturnType = a });
        analyzer.Analyze(second, new() { MaxLocals = 2, ParameterTypes = [_tables.Int, _tables.Int], ReturnType = _tables.Int });

        GetStacks(analysis).Should().Equal("", "Int", "", "B", "", "A");
        analysis.Code.Should().BeSameAs(first);
    }

}
