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

    /// <summary>
    /// The constant that names a method. Nothing asks what it is.
    /// </summary>
    const int CleanUp = 1;

    /// <summary>
    /// Finds the handlers whose instructions look like a fault handler.
    /// </summary>
    /// <param name="code"></param>
    /// <returns></returns>
    static Dictionary<int, FaultHandler> FindCandidates(TestCode code)
    {
        using var buffers = new LayoutBuffers();
        var result = code.ToCode();
        var states = TestCode.GetStates(result);
        FaultHandlers.FindCandidates(result, states, TryBlocks.FindBranches(result, states, buffers.Branches), buffers);
        return buffers.FaultHandlers;
    }

    /// <summary>
    /// What javac writes for finally: store the exception, clean up, throw it again.
    /// </summary>
    [TestMethod]
    public void HandlerForFinally()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                                                                       // 0
            .AddLocal(OpCode.Astore, 1).AddConstant(OpCode.InvokeStatic, CleanUp).AddLocal(OpCode.Aload, 1).Add(OpCode.Athrow)    // 2
            .Catch(0, 1, 2)).Should().Equal(new Dictionary<int, FaultHandler> { [2] = new(Handler: 2, Start: 3, End: 6, ExceptionLocal: 1) });
    }

    /// <summary>
    /// What Eclipse writes for synchronized: the exception stays on the operand stack.
    /// </summary>
    [TestMethod]
    public void HandlerWithExceptionOnStack()
    {
        FindCandidates(new TestCode()
            .Add(OpCode.Nop, OpCode.Return)                                      // 0
            .AddLocal(OpCode.Aload, 1).Add(OpCode.MonitorExit, OpCode.Athrow)    // 2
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
        code.AddLocal(OpCode.Astore, 1).AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifeq, FirstLoad + 2 * ThrowCount);
        for (var i = 0; i < ThrowCount; i++)
            code.AddLocal(OpCode.Aload, 1).Add(OpCode.Athrow);

        code.Add(OpCode.Return);
        for (var i = 0; i < EntryCount; i++)
            code.Catch(BranchCount, BranchCount + 1, Handler);

        FindCandidates(code).Should().BeEmpty();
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
            .Catch(0, 1, 2, catchType: 1)).Should().BeEmpty();
    }

    /// <summary>
    /// Other code branches into the handler, so its instructions can't stand after the try block instead.
    /// </summary>
    [TestMethod]
    public void BranchIntoHandler()
    {
        FindCandidates(new TestCode()
            .AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifeq, 4)                                                                  // 0
            .Add(OpCode.Return)                                                                                                   // 2
            .AddLocal(OpCode.Astore, 1).AddConstant(OpCode.InvokeStatic, CleanUp).AddLocal(OpCode.Aload, 1).Add(OpCode.Athrow)    // 3
            .Catch(0, 2, 3)).Should().BeEmpty();
    }

}
