using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Compiler2;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// The try blocks that <see cref="TryBlocks"/> makes of an exception table, without anything else.
/// </summary>
[TestClass]
public class IsolatedTryBlocksTests
{

    /// <summary>
    /// Creates the try blocks of a method in which no handler becomes a fault handler.
    /// </summary>
    /// <param name="code"></param>
    /// <returns></returns>
    static TryBlockTree Create(JvmCode code)
    {
        var buffers = new LayoutBuffers();
        var states = TestCode.GetStates(code);
        return TryBlocks.Create(code, states, TryBlocks.FindBranches(code, states, buffers.Branches), [], buffers);
    }

    /// <summary>
    /// The entry that comes first in the table is the innermost block.
    /// </summary>
    [TestMethod]
    public void NestedEntries()
    {
        var blocks = Create(new TestCode()
            .Add(OpCode.Nop, OpCode.Nop, OpCode.Nop, OpCode.Return)    // 0
            .Add(OpCode.Athrow)                                        // 4
            .Add(OpCode.Athrow)                                        // 5
            .Catch(1, 2, 4)
            .Catch(0, 3, 5)
            .ToCode());

        blocks.Count.Should().Be(3);
        blocks[1].Should().Be(new TryBlock(TryBlockTree.Method, Entry: 1, Handler: 5, CatchType: default, Start: 0, End: 3, Depth: 1));
        blocks[2].Should().Be(new TryBlock(Parent: 1, Entry: 0, Handler: 4, CatchType: default, Start: 1, End: 2, Depth: 2));
        blocks.GetBlock(0).Should().Be(1);
        blocks.GetBlock(1).Should().Be(2);
        blocks.GetBlock(3).Should().Be(TryBlockTree.Method);
    }

    /// <summary>
    /// Two entries overlap, but .NET only knows nested blocks. So the inner one becomes two blocks: one in the outer block and one after it.
    /// </summary>
    [TestMethod]
    public void OverlappingEntries()
    {
        var blocks = Create(new TestCode()
            .Add(OpCode.Nop, OpCode.Nop, OpCode.Nop, OpCode.Return)    // 0
            .Add(OpCode.Athrow)                                        // 4
            .Add(OpCode.Athrow)                                        // 5
            .Catch(1, 3, 4)
            .Catch(0, 2, 5)
            .ToCode());

        blocks.Count.Should().Be(4);
        blocks[1].Should().Be(new TryBlock(TryBlockTree.Method, Entry: 1, Handler: 5, CatchType: default, Start: 0, End: 2, Depth: 1));
        blocks[2].Should().Be(new TryBlock(Parent: 1, Entry: 0, Handler: 4, CatchType: default, Start: 1, End: 2, Depth: 2));
        blocks[3].Should().Be(new TryBlock(TryBlockTree.Method, Entry: 0, Handler: 4, CatchType: default, Start: 2, End: 3, Depth: 1));
    }

    /// <summary>
    /// In .NET a branch from outside can only lead to the beginning of a block. So the block begins anew at the target.
    /// </summary>
    [TestMethod]
    public void BranchIntoMiddle()
    {
        var blocks = Create(new TestCode()
            .AddLocal(OpCode.Iload, 0).AddBranch(OpCode.Ifeq, 3)    // 0
            .Add(OpCode.Nop, OpCode.Nop, OpCode.Return)             // 2
            .Add(OpCode.Athrow)                                     // 5
            .Catch(2, 4, 5)
            .ToCode());

        blocks.Count.Should().Be(3);
        (blocks[1].Start, blocks[1].End).Should().Be((2, 3));
        (blocks[2].Start, blocks[2].End).Should().Be((3, 4));
        blocks[2].Entry.Should().Be(blocks[1].Entry);
    }

    /// <summary>
    /// No instruction of the block can be executed, so there is none.
    /// </summary>
    [TestMethod]
    public void UnreachableInstructions()
    {
        Create(new TestCode().Add(OpCode.Return, OpCode.Nop, OpCode.Return, OpCode.Athrow).Catch(1, 2, 3).ToCode()).Count.Should().Be(1);
    }

}
