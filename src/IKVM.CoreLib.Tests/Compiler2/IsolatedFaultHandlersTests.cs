using System.Collections.Generic;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Which exception handlers <see cref="FaultHandlers"/> takes for a fault handler.
/// </summary>
[TestClass]
public class IsolatedFaultHandlersTests
{

    readonly FakeTables _tables = new();

    /// <summary>
    /// The constant that names a method without parameters.
    /// </summary>
    readonly int _cleanUp;

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public IsolatedFaultHandlersTests()
    {
        _cleanUp = _tables.AddMethod(_tables.CurrentClass, "cleanUp", _tables.Void);
    }

    /// <summary>
    /// Finds the handlers of a static method with a Throwable and an int as its parameters.
    /// </summary>
    /// <param name="code"></param>
    /// <returns></returns>
    Dictionary<int, FaultHandler> FindCandidates(TestCode code)
    {
        var analyzer = new MethodAnalyzer<FakeAnalyzerContext, FakeClassMethod, FakeType, FakeField, FakeMethod>(new(_tables, ClassFormatVersion.Java5));
        var buffers = new LayoutBuffers();
        var analysis = analyzer.Analyze(code.ToCode(), new() { MaxLocals = 3, ParameterTypes = [_tables.Throwable, _tables.Int] });
        FaultHandlers.FindCandidates(analysis.Code, analysis.States, TryBlocks.FindBranches(analysis.Code, analysis.States, buffers.Branches), buffers);
        return buffers.FaultHandlers;
    }

    /// <summary>
    /// What javac writes for finally: store the exception, clean up, throw it again.
    /// </summary>
    [TestMethod]
    public void HandlerForFinally()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                                                                        // 0
            .AddLocal(OpCode.Astore, 1).AddConstant(OpCode.InvokeStatic, _cleanUp).AddLocal(OpCode.Aload, 1).Add(OpCode.Athrow)    // 2
            .Catch(0, 1, 2)).Should().Equal(new Dictionary<int, FaultHandler> { [2] = new(Handler: 2, Start: 3, End: 6, ExceptionLocal: 1) });
    }

    /// <summary>
    /// The exception stays on the operand stack while the handler releases a lock. Eclipse's compiler writes that for synchronized.
    /// </summary>
    [TestMethod]
    public void ExceptionOnStack()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                      // 0
            .AddLocal(OpCode.Aload, 0).Add(OpCode.MonitorExit, OpCode.Athrow)    // 2
            .Catch(0, 1, 2)).Should().Equal(new Dictionary<int, FaultHandler> { [2] = new(Handler: 2, Start: 2, End: 5, FaultHandler.OnOperandStack) });
    }

    /// <summary>
    /// A branch leads over every athrow of the handler, so it takes a while to find out that this is no fault handler. That must not begin anew for each
    /// entry of the exception table.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    public void HandlerOfManyEntries()
    {
        const int BranchCount = 10000, ThrowCount = 15000, EntryCount = 65535;
        const int Handler = BranchCount + 2, FirstLoad = Handler + 3;

        var code = new TestCode();
        for (var i = 0; i < BranchCount; i++)
            code.AddBranch(OpCode.Goto, i + 1);

        code.Add(OpCode.Nop, OpCode.Return);
        code.AddLocal(OpCode.Astore, 2).AddLocal(OpCode.Iload, 1).AddBranch(OpCode.Ifeq, FirstLoad + 2 * ThrowCount);
        for (var i = 0; i < ThrowCount; i++)
            code.AddLocal(OpCode.Aload, 2).Add(OpCode.Athrow);

        code.Add(OpCode.Return);
        for (var i = 0; i < EntryCount; i++)
            code.Catch(BranchCount, BranchCount + 1, Handler);

        FindCandidates(code).Should().BeEmpty();
    }

    /// <summary>
    /// It doesn't matter what else the handler does, as long as the exception stays on the stack below.
    /// </summary>
    [TestMethod]
    public void ExceptionOnStackDuringCall()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                                           // 0
            .AddConstant(OpCode.InvokeStatic, _cleanUp).AddInt32(1).Add(OpCode.Pop, OpCode.Athrow)    // 2
            .Catch(0, 1, 2)).Should().Equal(new Dictionary<int, FaultHandler> { [2] = new(Handler: 2, Start: 2, End: 6, FaultHandler.OnOperandStack) });
    }

    /// <summary>
    /// The handler protects its own monitorexit, too. Eclipse's compiler writes that. If the monitorexit failed, Java would execute the handler again and
    /// again.
    /// </summary>
    [TestMethod]
    public void ProtectedRelease()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                      // 0
            .AddLocal(OpCode.Aload, 0).Add(OpCode.MonitorExit, OpCode.Athrow)    // 2
            .Catch(0, 1, 2)
            .Catch(2, 4, 2)).Should().ContainKey(2);
    }

    /// <summary>
    /// The handler releases many locks, and all entries of a long exception table protect that. If the compiler looked at the instructions for each entry
    /// again, it would take very long.
    /// </summary>
    [TestMethod]
    [Timeout(20000)]
    public void ManyProtectedReleases()
    {
        const int ReleaseCount = 30000, EntryCount = 65535;
        const int Handler = 2, Athrow = Handler + 2 * ReleaseCount;

        var code = new TestCode().Add(OpCode.Nop, OpCode.Return);
        for (var i = 0; i < ReleaseCount; i++)
            code.AddLocal(OpCode.Aload, 0).Add(OpCode.MonitorExit);

        code.Add(OpCode.Athrow);
        for (var i = 0; i < EntryCount; i++)
            code.Catch(0, Athrow, Handler);

        FindCandidates(code).Should().ContainKey(Handler);
    }

    /// <summary>
    /// The handler protects its own monitorexit and calls a method before. If the monitorexit fails, Java calls the method a second time.
    /// </summary>
    [TestMethod]
    public void CallBeforeProtectedRelease()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                                                                 // 0
            .AddConstant(OpCode.InvokeStatic, _cleanUp).AddLocal(OpCode.Aload, 0).Add(OpCode.MonitorExit, OpCode.Athrow)    // 2
            .Catch(0, 1, 2)
            .Catch(3, 5, 2)).Should().BeEmpty();
    }

    /// <summary>
    /// The handler protects its own monitorexit and calls a method afterwards. If the monitorexit failed, Java would never come to the call.
    /// </summary>
    [TestMethod]
    public void CallAfterProtectedRelease()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                                                                     // 0
            .AddLocal(OpCode.Aload, 0).Add(OpCode.MonitorExit).AddConstant(OpCode.InvokeStatic, _cleanUp).Add(OpCode.Athrow)    // 2
            .Catch(0, 1, 2)
            .Catch(2, 4, 2)).Should().ContainKey(2);
    }

    /// <summary>
    /// The handler protects its own monitorexit and stores another lock before. If the monitorexit fails, it can succeed the second time.
    /// </summary>
    [TestMethod]
    public void StoreBeforeProtectedRelease()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                                                                           // 0
            .AddLocal(OpCode.Aload, 0).AddLocal(OpCode.Aload, 0).AddLocal(OpCode.Astore, 2).Add(OpCode.MonitorExit, OpCode.Athrow)    // 2
            .Catch(0, 1, 2)
            .Catch(2, 6, 2)).Should().BeEmpty();
    }

    /// <summary>
    /// The handler gives a copy of the exception to a method. A fault handler has no exception that it could copy.
    /// </summary>
    [TestMethod]
    public void ExceptionOnStackIsUsed()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                                                                                                          // 0
            .Add(OpCode.Dup).AddConstant(OpCode.InvokeStatic, _tables.AddMethod(_tables.CurrentClass, "log", _tables.Void, _tables.Throwable)).Add(OpCode.Athrow)    // 2
            .Catch(0, 1, 2)).Should().BeEmpty();
    }

    /// <summary>
    /// What is thrown at the end is another exception.
    /// </summary>
    [TestMethod]
    public void OtherExceptionIsThrown()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                  // 0
            .AddLocal(OpCode.Aload, 0).Add(OpCode.Athrow)    // 2
            .Catch(0, 1, 2)).Should().BeEmpty();
    }

    /// <summary>
    /// A return in the handler drops the exception, so it isn't thrown again.
    /// </summary>
    [TestMethod]
    public void HandlerWithReturn()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                   // 0
            .AddLocal(OpCode.Astore, 1).Add(OpCode.Return)    // 2
            .Catch(0, 1, 2)).Should().BeEmpty();
    }

    /// <summary>
    /// The handler only gets exceptions of one class. A fault handler gets all of them.
    /// </summary>
    [TestMethod]
    public void HandlerForOneClass()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                             // 0
            .AddLocal(OpCode.Astore, 1).AddLocal(OpCode.Aload, 1).Add(OpCode.Athrow)    // 2
            .Catch(0, 1, 2, _tables.AddClassConstant(_tables.Throwable))).Should().BeEmpty();
    }

    /// <summary>
    /// Other code branches into the handler, so its instructions can't stand after the try block instead.
    /// </summary>
    [TestMethod]
    public void BranchIntoHandler()
    {
        FindCandidates(new TestCode()
            .AddLocal(OpCode.Iload, 1).AddBranch(OpCode.Ifeq, 4)                                                                   // 0
            .Add(OpCode.Return)                                                                                                    // 2
            .AddLocal(OpCode.Astore, 0).AddConstant(OpCode.InvokeStatic, _cleanUp).AddLocal(OpCode.Aload, 0).Add(OpCode.Athrow)    // 3
            .Catch(0, 2, 3)).Should().BeEmpty();
    }

}
