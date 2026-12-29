using System;
using System.Linq;
using System.Threading;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.CodeAnalysis;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// What the compiler does with a wrong method, what one method leaves for the next one, and what happens with a class file that is made
/// to take much time and memory.
/// </summary>
[TestClass]
public class MethodCompilerTests : CompilerTestBase
{

    /// <summary>
    /// If the code of a method is wrong, only this method throws the error, when it is called. The others can be used.
    /// </summary>
    [TestMethod]
    public void WrongMethodThrowsWhenCalled()
    {
        var methods = CompileAll(
            new(AccessFlag.Static, "wrong", "()V", (code, _) => code.Iadd().Return()),
            new(AccessFlag.Static, "right", "(I)I", (code, _) => code.Iload0().Ireturn()));

        methods[0].Error.Should().BeOfType<VerifyException>();
        methods[0].Invoking(m => m.CreateDelegate<Action>()()).Should().Throw<JavaError>().WithMessage("java.lang.VerifyError: Operand stack underflow (offset 0)");
        methods[1].Error.Should().BeNull();
        methods[1].Cil.Should().Equal("ldarg 0", "ret");
    }

    /// <summary>
    /// Some errors in the exception table are only found while the method is verified, but they are errors of the class file.
    /// </summary>
    [TestMethod]
    public void MalformedExceptionTableThrowsWhenCalled()
    {
        var method = Compile("()V", (code, tables) =>
        {
            code.Sipush(1).Pop().Return().Pop().Return();
            tables.Catch(1, 4, 5);
        });

        method.Error.Should().BeOfType<ClassFormatException>();
        method.Invoking(m => m.CreateDelegate<Action>()()).Should().Throw<JavaError>().WithMessage("java.lang.ClassFormatError: Illegal exception table start_pc 1*");
    }

    /// <summary>
    /// When the CIL is written, the code has already been found correct. So an exception from there comes out of the compiler, whatever it is, and
    /// doesn't become an error of the method.
    /// </summary>
    [TestMethod]
    public void ExceptionWhileWritingIsNoErrorOfTheCode()
    {
        Settings = new() { IntrinsicMistake = new BytecodeVerificationException("This is about something else") };

        FluentActions.Invoking(() => Compile("(LUnsafe;)I", code => code
            .Aload0().AconstNull().Ldc2W(Long(8)).InvokeVirtual(Method("Unsafe", "getInt", "(Ljava/lang/Object;J)I")).Ireturn())).Should()
            .Throw<BytecodeVerificationException>().Which.Should().BeSameAs(Settings.IntrinsicMistake);
    }

    /// <summary>
    /// Whatever goes wrong in a method leaves nothing for the next one: an instruction in a try block, one in an exception handler, and one
    /// after a volatile store, whose memory barrier hasn't been written yet.
    /// </summary>
    [TestMethod]
    public void ErrorsLeaveNothing()
    {
        var methods = CompileAll(
            new(AccessFlag.Static, "wrongInTryBlock", "()V", (code, tables) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();

                code.MarkLabel(start).Iadd();
                code.MarkLabel(end).Return();
                code.MarkLabel(handler).Athrow();
                tables.Catch(start, end, handler);
            }),
            new(AccessFlag.Static, "wrongInHandler", "()V", (code, tables) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();

                code.MarkLabel(start).InvokeStatic(Method("Lib", "work", "()V"));
                code.MarkLabel(end).Return();
                code.MarkLabel(handler).Astore0().Iadd().Aload0().Athrow();
                tables.Catch(start, end, handler);
            }),
            new(AccessFlag.Static, "wrongAfterStore", "(I)V", (code, _) => code.Iload0().PutStatic(Field("Box", "volatileA", "I")).Iadd().Return()),
            new(AccessFlag.Static, "right", "()V", (code, _) => code.Return()));

        methods.Take(3).Should().OnlyContain(m => m.Error is VerifyException);
        methods[3].Cil.Should().Equal("ret");
    }

    /// <summary>
    /// The local variables, labels and lines of a method don't belong to the next one.
    /// </summary>
    [TestMethod]
    public void MethodsAreIndependent()
    {
        TestMethodDefinition[] definitions =
        [
            new(AccessFlag.Static, "loop", "(I)I", (code, _) =>
            {
                var loop = code.DefineLabel();
                var end = code.DefineLabel();

                code.Iconst0().Istore1();
                code.MarkLabel(loop).Iload0().Ifle(end);
                code.Iload1().Iload0().Iadd().Istore1().Iinc(0, -1).Goto(loop);
                code.MarkLabel(end).Iload1().Ireturn();
            }),
            new(AccessFlag.Static, "handler", "()I", (code, tables) =>
            {
                var start = code.DefineLabel();
                var end = code.DefineLabel();
                var handler = code.DefineLabel();

                code.MarkLabel(start).InvokeStatic(Method("Lib", "fail", "()V")).Iconst0();
                code.MarkLabel(end).Ireturn();
                code.MarkLabel(handler).Pop().Iconst1().Ireturn();
                tables.Catch(start, end, handler);
            }),
            new(AccessFlag.Static, "simple", "(J)J", (code, _) => code.Lload0().Lreturn()),
        ];

        var together = CompileAll(definitions);
        var reversed = CompileAll(definitions.AsEnumerable().Reverse().ToArray()).AsEnumerable().Reverse().ToArray();
        for (var i = 0; i < definitions.Length; i++)
        {
            var alone = CompileAll(definitions[i])[0];
            together[i].Cil.Should().Equal(alone.Cil);
            reversed[i].Cil.Should().Equal(alone.Cil);
        }

        together[0].CreateDelegate<Func<int, int>>()(4).Should().Be(10);
        together[1].CreateDelegate<Func<int>>()().Should().Be(1);
    }

    /// <summary>
    /// A class file of Java 6 can have wrong stack map frames. Then the analyzer infers the types, as HotSpot does.
    /// </summary>
    [TestMethod]
    public void WrongFrameInJava6()
    {
        Version = ClassFormatVersion.Java6;
        writeMethod().Error.Should().BeNull();

        Version = ClassFormatVersion.Java7;
        writeMethod().Error.Should().BeOfType<VerifyException>();

        CompiledMethod writeMethod() => Compile("(I)I", (code, tables) =>
        {
            var next = code.DefineLabel();

            code.Iload0().Ifeq(next);
            tables.Frame(["java/lang/String"]);
            code.MarkLabel(next).Iload0().Ireturn();
        });
    }

    #region Limits

    /// <summary>
    /// The analyzer keeps the types of all local variables for each merge point. Here that would be 600 million types, for a method of 60 KB. It gives
    /// up long before.
    /// </summary>
    [TestMethod]
    public void TooManyTypesAtMergePoints()
    {
        CompileBranches(mergePointCount: 10000, localCount: 60000).Error.Should().BeOfType<VerifyException>();
        CompileBranches(mergePointCount: 100, localCount: 60000).Error.Should().BeNull();
    }

    /// <summary>
    /// A method with nothing but statements like <c>int x = flag ? 1 : 2;</c>. There is one local variable more after each of them, so all merge points
    /// together have 9 million. HotSpot has no limit for that, so the one of the analyzer must not refuse what a Java compiler can write.
    /// </summary>
    [TestMethod]
    public void ManyConditionalExpressions()
    {
        const int Count = 3000;

        var method = Compile("(I)I", code =>
        {
            for (ushort i = 1; i <= Count; i++)
            {
                var other = code.DefineLabel();
                var store = code.DefineLabel();

                code.Iload0().Ifeq(other);
                code.Iconst1().Goto(store);
                code.MarkLabel(other).Iconst2();
                code.MarkLabel(store).Istore(i);
            }

            code.Iload(Count).Ireturn();
        }, maxLocals: Count + 1).CreateDelegate<Func<int, int>>();
        method(1).Should().Be(1);
        method(0).Should().Be(2);
    }

    /// <summary>
    /// Compiles a method with many merge points, of whose local variables the last one is used.
    /// </summary>
    /// <param name="mergePointCount"></param>
    /// <param name="localCount"></param>
    /// <returns></returns>
    CompiledMethod CompileBranches(int mergePointCount, int localCount) => Compile("(I)V", code =>
    {
        code.Iconst0().Istore((ushort)(localCount - 1));
        for (var i = 0; i < mergePointCount; i++)
        {
            var next = code.DefineLabel();
            code.Iload0().Ifeq(next);
            code.Nop().MarkLabel(next);
        }

        code.Return();
    }, maxLocals: localCount);

    /// <summary>
    /// In every pass over the loop, each type moves to the next local variable. So the last local variable only gets its type after as many passes as
    /// there are local variables, and the analyzer must not keep what it has found out in each of them.
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    public void TypesThatMoveThroughLocalVariables()
    {
        const int LocalCount = 1000;

        Compile("(ILjava/lang/String;)V", code =>
        {
            var loop = code.DefineLabel();

            for (ushort i = 2; i < LocalCount; i++)
                code.AconstNull().Astore(i);

            code.MarkLabel(loop);
            for (ushort i = LocalCount - 1; i > 1; i--)
                code.Aload((ushort)(i - 1)).Astore(i);

            code.Iload0().Ifne(loop);
            code.Return();
        }, maxLocals: LocalCount).Error.Should().BeNull();
    }

    /// <summary>
    /// The compiler calls itself for a fault handler in another one. If they are too deep in each other, the outer ones stay catch handlers, so that a
    /// thread with a small stack is enough.
    /// </summary>
    /// <param name="depth"></param>
    /// <param name="hasFaultHandlers"></param>
    [TestMethod]
    [DataRow(10, true)]
    [DataRow(1500, false)]
    public void FaultHandlersInFaultHandlers(int depth, bool hasFaultHandlers)
    {
        CompiledMethod? method = null;
        var thread = new Thread(() => method = Compile("()V", (code, tables) => WriteNestedHandlers(code, tables, depth), maxLocals: depth + 1), maxStackSize: 256 * 1024);
        thread.Start();
        thread.Join();

        method!.Error.Should().BeNull();
        method.Cil.Count(i => i == "fault").Should().Be(hasFaultHandlers ? depth + 1 : 0);
    }

    /// <summary>
    /// Writes a try block whose exception handler has a try block with an exception handler, and so on. Each handler makes a call, and throws its exception
    /// again at the end.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="tables"></param>
    /// <param name="depth">The number of handlers that have another one.</param>
    void WriteNestedHandlers(CodeBuilder code, MethodTables tables, int depth)
    {
        var starts = Enumerable.Range(0, depth + 1).Select(_ => code.DefineLabel()).ToArray();
        var handlers = Enumerable.Range(0, depth + 1).Select(_ => code.DefineLabel()).ToArray();
        var ends = Enumerable.Range(0, depth).Select(_ => code.DefineLabel()).ToArray();

        code.MarkLabel(starts[0]).InvokeStatic(Method("Lib", "work", "()V")).Return();
        for (var i = 0; i < depth; i++)
        {
            code.MarkLabel(handlers[i]).Astore((ushort)i);
            code.MarkLabel(starts[i + 1]).InvokeStatic(Method("Lib", "work", "()V")).Goto(ends[i]);
        }

        code.MarkLabel(handlers[depth]).Astore((ushort)depth).Aload((ushort)depth).Athrow();
        for (var i = depth - 1; i >= 0; i--)
            code.MarkLabel(ends[i]).Aload((ushort)i).Athrow();

        for (var i = depth; i >= 0; i--)
            tables.Catch(starts[i], handlers[i], handlers[i]);
    }

    /// <summary>
    /// The arguments that have been pushed stay on the evaluation stack at a merge point. If every condition stored all of them in local variables and
    /// loaded them again, there would be half a million instructions.
    /// </summary>
    [TestMethod]
    public void ManyConditionsInOneExpression()
    {
        const int ConditionCount = 250;

        var method = Compile("(I)I", code =>
        {
            for (var i = 0; i < ConditionCount; i++)
            {
                var other = code.DefineLabel();
                var end = code.DefineLabel();

                code.Iload0().Ifeq(other);
                code.Bipush(7).Goto(end);
                code.MarkLabel(other).Bipush(9);
                code.MarkLabel(end);
            }

            for (var i = 1; i < ConditionCount; i++)
                code.Iadd();

            code.Ireturn();
        }, maxStack: ConditionCount);

        method.Cil.Count.Should().BeLessThan(9 * ConditionCount);
        method.CreateDelegate<Func<int, int>>()(1).Should().Be(7 * ConditionCount);
        method.CreateDelegate<Func<int, int>>()(0).Should().Be(9 * ConditionCount);
    }

    /// <summary>
    /// Every divided try block has a fault handler with the next one in it. If the handlers were written for each half, there would be 2 to the power of 14
    /// of the innermost one.
    /// </summary>
    [TestMethod]
    public void DividedBlocksDoNotMultiplyHandlers()
    {
        const int Depth = 14;

        Compile("()V", (code, tables) =>
        {
            writeLevel(0);
            code.Return();

            void writeLevel(int level)
            {
                if (level == Depth)
                {
                    code.Nop();
                    return;
                }

                var firstStart = code.DefineLabel();
                var firstEnd = code.DefineLabel();
                var secondStart = code.DefineLabel();
                var secondEnd = code.DefineLabel();
                var handler = code.DefineLabel();
                var end = code.DefineLabel();

                code.MarkLabel(firstStart).InvokeStatic(Method("Lib", "one", "()V"));
                code.MarkLabel(firstEnd).InvokeStatic(Method("Lib", "two", "()V"));
                code.MarkLabel(secondStart).InvokeStatic(Method("Lib", "three", "()V"));
                code.MarkLabel(secondEnd).Goto(end);

                code.MarkLabel(handler).Astore((ushort)level);
                writeLevel(level + 1);
                code.Aload((ushort)level).Athrow();
                code.MarkLabel(end);

                // the entries of an inner block come first
                tables.Catch(firstStart, firstEnd, handler);
                tables.Catch(secondStart, secondEnd, handler);
            }
        }, maxLocals: Depth + 1).Cil.Count.Should().BeInRange(100, 600);
    }

    /// <summary>
    /// Nothing in the compiler calls itself for a try block in another one.
    /// </summary>
    [TestMethod]
    [Timeout(60000)]
    public void ManyNestedTryBlocks()
    {
        const int BlockCount = 2000;

        var method = Compile("(I)I", (code, tables) =>
        {
            var starts = Enumerable.Range(0, BlockCount).Select(_ => code.DefineLabel()).ToArray();
            var end = code.DefineLabel();

            foreach (var start in starts)
                code.MarkLabel(start).Nop();

            code.Iload0().InvokeStatic(Method("Lib", "get", "(I)I"));
            code.Ireturn();
            code.MarkLabel(end).Pop().Iconst0().Ireturn();

            foreach (var start in starts.AsEnumerable().Reverse())
                tables.Catch(start, end, end, "Failure");
        });

        method.Error.Should().BeNull();
        method.Cil.Should().Contain("try");
    }

    #endregion

}
