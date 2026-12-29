using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

using MethodAnalyzer = MethodAnalyzer<FakeAnalyzerContext, FakeClassMethod, FakeType, FakeField, FakeMethod>;
using MethodWriter = MethodWriter<FakeWriterContext, ListingGenerator, FakeClassMethod, FakeType, FakeField, FakeMethod, FakeClrType, FakeClrField, FakeClrMethod, FakeLabel, FakeLocal>;

/// <summary>
/// The writer on its own. There is no class file, no runtime and no .NET behind it: types, methods, labels and local variables are only numbers and names,
/// and the CIL is a listing.
/// </summary>
[TestClass]
public class IsolatedWriterTests
{

    readonly FakeTables _tables = new();

    /// <summary>
    /// Writes a static method.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="method"></param>
    /// <param name="ignoresNopBeforeReturn">Whether the JIT makes a tail call in spite of a nop between the call and ret.</param>
    /// <returns>The listing of its CIL.</returns>
    string[] Write(TestCode code, FakeClassMethod method, bool ignoresNopBeforeReturn = false)
    {
        var analyzer = new MethodAnalyzer(new(_tables, ClassFormatVersion.Java5));
        var buffers = new LayoutBuffers();
        var writer = new MethodWriter(new(_tables, ignoresNopBeforeReturn));

        var analysis = analyzer.Analyze(code.ToCode(), method);
        var layout = MethodLayout<FakeType>.Create(analysis, buffers);
        var il = new ListingGenerator();
        writer.Write(layout, method, il);
        return il.List();
    }

    /// <summary>
    /// Adds a static method of the current class.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="returnType"></param>
    /// <param name="parameterTypes"></param>
    /// <returns>The constant that names it.</returns>
    MethodrefConstantHandle AddMethod(string name, FakeType returnType, params FakeType[] parameterTypes) => _tables.AddMethod(_tables.CurrentClass, name, returnType, parameterTypes);

    /// <summary>
    /// <c>return a > b ? a : b;</c>. The value stays on the stack where the two paths meet.
    /// </summary>
    [TestMethod]
    public void ConditionalExpression()
    {
        Write(new TestCode()
            .AddLocal(OpCode.Iload, 0).AddLocal(OpCode.Iload, 1).AddBranch(OpCode.IfIcmple, 5)    // 0
            .AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Goto, 6)                                  // 3
            .AddLocal(OpCode.Iload, 1)                                                            // 5
            .Add(OpCode.Ireturn),                                                                 // 6
            new() { MaxLocals = 2, ParameterTypes = [_tables.Int, _tables.Int], ReturnType = _tables.Int }).Should().Equal(
                "ldarg 0", "ldarg 1", "ble L0",
                "ldarg 0", "br L1",
                "L0:", "ldarg 1",
                "L1:", "ret");
    }

    /// <summary>
    /// <c>use(getMissing(), getNumber());</c>. The class of the first argument can't be loaded, so .NET has to look whether it is what the parameter wants.
    /// It can only do that on top of the stack, so the second argument is out of the way in a local variable meanwhile. A constant doesn't need one.
    /// </summary>
    [TestMethod]
    public void ConversionBelowTopOfStack()
    {
        var known = _tables.AddClass("Known");
        var getMissing = AddMethod("getMissing", _tables.AddUnloadableClass("Missing"));
        var use = AddMethod("use", _tables.Void, known, _tables.Int);

        Write(new TestCode()
            .AddConstant(OpCode.InvokeStatic, getMissing).AddConstant(OpCode.InvokeStatic, AddMethod("getNumber", _tables.Int)).AddConstant(OpCode.InvokeStatic, use)
            .Add(OpCode.Return), new()).Should().Equal(
                "call getMissing", "call getNumber",
                "stloc 0", "castclass Known", "ldloc 0",
                "call use", "clear stack", "ret");

        Write(new TestCode()
            .AddConstant(OpCode.InvokeStatic, getMissing).AddInt32(5).AddConstant(OpCode.InvokeStatic, use)
            .Add(OpCode.Return), new()).Should().Equal(
                "call getMissing", "ldc.i4 5",
                "pop", "castclass Known", "ldc.i4 5",
                "call use", "clear stack", "ret");
    }

    /// <summary>
    /// Only the beginning of the try block stands between the first goto and its target, so nothing has to be written for it. The second one leads out of the
    /// block. That needs a leave, although its target is the next instruction, too.
    /// </summary>
    [TestMethod]
    public void BranchesAtBordersOfTryBlock()
    {
        Write(new TestCode()
            .AddBranch(OpCode.Goto, 1)                                                                      // 0
            .AddConstant(OpCode.InvokeStatic, AddMethod("work", _tables.Void)).AddBranch(OpCode.Goto, 3)    // 1, the try block
            .Add(OpCode.Return)                                                                             // 3
            .Add(OpCode.Pop, OpCode.Return)                                                                 // 4, the handler
            .Catch(1, 3, 4, _tables.AddClassConstant(_tables.Throwable)), new()).Should().Equal(
                "try", "call work", "leave L0",
                "catch Exception", "ldc.i4 2", "call MapException<Exception>", "pop", "leave L1", "end",
                "L0:", "ret",
                "L1:", "ret");
    }

    /// <summary>
    /// <c>finally { if (isOpen) close(); }</c> after a try block that the exception table protects in two parts. javac does that if there is a return in the
    /// middle. The handler is written after each part, and its condition needs a label of its own in each copy.
    /// </summary>
    [TestMethod]
    public void CopiesOfHandlerHaveTheirOwnLabels()
    {
        Write(new TestCode()
            .AddConstant(OpCode.InvokeStatic, AddMethod("first", _tables.Void))                        // 0, the first part
            .AddConstant(OpCode.InvokeStatic, AddMethod("between", _tables.Void))                      // 1
            .AddConstant(OpCode.InvokeStatic, AddMethod("second", _tables.Void)).Add(OpCode.Return)    // 2, the second part
            .AddLocal(OpCode.Astore, 1).AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifeq, 8)            // 4, the handler
            .AddConstant(OpCode.InvokeStatic, AddMethod("close", _tables.Void))                        // 7
            .AddLocal(OpCode.Aload, 1).Add(OpCode.Athrow)                                              // 8
            .Catch(0, 1, 4).Catch(2, 3, 4), new() { MaxLocals = 2, ParameterTypes = [_tables.Int] }).Should().Equal(
                "try", "call first", "leave L0",
                "fault", "ldarg 0", "brfalse L1", "call close", "L1:", "endfinally", "end",
                "L0:", "call between",
                "try", "call second", "leave L2",
                "fault", "ldarg 0", "brfalse L3", "call close", "L3:", "endfinally", "end",
                "L2:", "ret");
    }

    /// <summary>
    /// If a call is the last thing that a method does, the JIT can replace the method by it, and then the method is missing in stack traces. So something
    /// stands between the call and ret. Instructions that nothing is written for don't count.
    /// </summary>
    [TestMethod]
    public void CallBeforeReturn()
    {
        var getNumber = AddMethod("getNumber", _tables.Int);
        var method = new FakeClassMethod() { ReturnType = _tables.Int };

        Write(getCode(), method).Should().Equal("call getNumber", "nop", "ret");
        Write(getCode(), method, ignoresNopBeforeReturn: true).Should().Equal("call getNumber", "ldnull", "pop", "ret");

        TestCode getCode() => new TestCode().AddConstant(OpCode.InvokeStatic, getNumber).Add(OpCode.Nop).AddBranch(OpCode.Goto, 3).Add(OpCode.Ireturn);
    }

}
