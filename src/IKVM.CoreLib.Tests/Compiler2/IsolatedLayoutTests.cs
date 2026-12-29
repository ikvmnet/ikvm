using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// The order in which <see cref="MethodLayout{TJvmType}"/> puts the parts of a method. Its only input is what the analyzer has found out, and that comes
/// from code that was put together by hand.
/// </summary>
[TestClass]
public class IsolatedLayoutTests
{

    readonly FakeTables _tables = new();

    /// <summary>
    /// The constant that names a method without parameters.
    /// </summary>
    readonly MethodrefConstantHandle _work;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public IsolatedLayoutTests()
    {
        _work = _tables.AddMethod(_tables.CurrentClass, "work", _tables.Void);
    }

    /// <summary>
    /// Creates the layout of a static method that gets an object and returns nothing.
    /// </summary>
    /// <param name="code"></param>
    /// <returns></returns>
    MethodLayout<FakeType> CreateLayout(TestCode code)
    {
        var analyzer = new MethodAnalyzer<FakeAnalyzerContext, FakeClassMethod, FakeType, FakeField, FakeMethod>(new(_tables, ClassFormatVersion.Java5));
        var buffers = new LayoutBuffers();
        return MethodLayout<FakeType>.Create(analyzer.Analyze(code.ToCode(), new() { MaxLocals = 3, ParameterTypes = [_tables.Object] }), buffers);
    }

    /// <summary>
    /// Lists the parts of a method.
    /// </summary>
    /// <param name="layout"></param>
    /// <returns></returns>
    static string[] GetItems(MethodLayout<FakeType> layout) => layout.Items.ToArray().Select(i => i.Kind is LayoutItemKind.TryEnd ? $"{i.Kind}" : i.End == 0 ? $"{i.Kind} {i.Start}" : $"{i.Kind} {i.Start}-{i.End}").ToArray();

    /// <summary>
    /// Without exception handlers the order is that of the Java code.
    /// </summary>
    [TestMethod]
    public void MethodWithoutTryBlocks()
    {
        GetItems(CreateLayout(new TestCode().AddConstant(OpCode.InvokeStatic, _work).Add(OpCode.Return))).Should().Equal("Instructions 0-2");
    }

    /// <summary>
    /// A catch handler stays where it is. After the try block there is only what leads to it.
    /// </summary>
    [TestMethod]
    public void CatchHandler()
    {
        GetItems(CreateLayout(new TestCode()
            .AddConstant(OpCode.InvokeStatic, _work).Add(OpCode.Return)    // 0
            .Add(OpCode.Pop, OpCode.Return)                                // 2
            .Catch(0, 1, 2, _tables.AddClassConstant(_tables.Throwable)))).Should().Equal(
                "TryBegin 0",
                "Instructions 0-1",
                "Catch 2",
                "TryEnd",
                "Instructions 1-4");
    }

    /// <summary>
    /// The handler for finally stands directly after its try block and nowhere else. It doesn't store the exception, and its athrow becomes the end
    /// of the fault handler. This is the example in the README of the compiler.
    /// </summary>
    [TestMethod]
    public void FaultHandlerAfterTryBlock()
    {
        GetItems(CreateLayout(new TestCode()
            .AddConstant(OpCode.InvokeStatic, _work).AddConstant(OpCode.InvokeStatic, _work).AddBranch(OpCode.Goto, 7)          // 0
            .AddLocal(OpCode.Astore, 1).AddConstant(OpCode.InvokeStatic, _work).AddLocal(OpCode.Aload, 1).Add(OpCode.Athrow)    // 3
            .Add(OpCode.Return)                                                                                                 // 7
            .Catch(0, 1, 3))).Should().Equal(
                "TryBegin 0",
                "Instructions 0-1",
                "FaultBegin 4-7",
                "Instructions 4-5",
                "FaultExit 5",
                "TryEnd",
                "Instructions 1-3",
                "Instructions 7-8");
    }

    /// <summary>
    /// A synchronized statement gets a finally handler, which releases the lock on every way out. So the release at the normal end is left out.
    /// </summary>
    /// <remarks>
    /// javac's exception table has two entries with the same handler, for the block and for the beginning of the handler itself. Only a goto stands
    /// between them, so it belongs to the try block.
    /// </remarks>
    [TestMethod]
    public void FinallyHandlerForSynchronized()
    {
        var layout = CreateLayout(new TestCode()
            .AddLocal(OpCode.Aload, 0).Add(OpCode.Dup).AddLocal(OpCode.Astore, 1).Add(OpCode.MonitorEnter)    // 0
            .AddConstant(OpCode.InvokeStatic, _work)                                                          // 4
            .AddLocal(OpCode.Aload, 1).Add(OpCode.MonitorExit)                                                // 5
            .AddBranch(OpCode.Goto, 13)                                                                       // 7
            .AddLocal(OpCode.Astore, 2)                                                                       // 8
            .AddLocal(OpCode.Aload, 1).Add(OpCode.MonitorExit)                                                // 9
            .AddLocal(OpCode.Aload, 2).Add(OpCode.Athrow)                                                     // 11
            .Add(OpCode.Return)                                                                               // 13
            .Catch(4, 7, 8)
            .Catch(8, 11, 8));

        GetItems(layout).Should().Equal(
            "Instructions 0-4",
            "TryBegin 4",
            "Instructions 4-8",
            "FinallyBegin 9-13",
            "Instructions 9-11",
            "FaultExit 11",
            "TryEnd",
            "Instructions 13-14");
        layout.IsRemovedRelease(5).Should().BeTrue();
    }

}
