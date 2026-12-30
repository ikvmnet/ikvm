using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Linking;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// What a debugger and stack traces need: lines, and the names of local variables.
/// </summary>
[TestClass]
public class DebuggingInformationTests : CompilerTestBase
{

    /// <summary>
    /// Initializes a new instance.
    /// </summary>
    public DebuggingInformationTests() => Settings = new() { EmitsSymbols = true };

    /// <summary>
    /// Two variables of the source that use the same local variable one after the other get two of their own.
    /// </summary>
    [TestMethod]
    public void VariablesInSameLocalVariable()
    {
        Compile("(I)V", (code, method) =>
        {
            var start = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.MarkLabel(start);
            code.Iload0().Iconst1().Iadd().Istore1();
            code.MarkLabel(a);
            code.Iload1().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.MarkLabel(b);
            code.Iconst5().Istore1();
            code.MarkLabel(c);
            code.Iload1().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.Return();
            code.MarkLabel(d);
            method.Name("first", 1, a, b);
            method.Name("second", 1, c, d);
            method.Name("parameter", 0, start, d);
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "stloc 0",
            "{",
            "// first is in 0",
            "ldloc 0",
            "call Lib.use",
            "}",
            "ldc.i4 5",
            "stloc 1",
            "{",
            "// second is in 1",
            "ldloc 1",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret",
            "}");
    }

    /// <summary>
    /// A debugger may look at a variable that no instruction loads.
    /// </summary>
    [TestMethod]
    public void VariableThatNobodyLoads()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Iconst5().Istore0();
            code.MarkLabel(a);
            code.AconstNull().Astore1();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            method.Name("number", 0, a, c);
            method.Name("nothing", 1, b, c);
        }).Cil.Should().Equal(
            "ldc.i4 5",
            "stloc 0",
            "{",
            "// number is in 0",
            "{",
            "// nothing is in 1",
            "ret",
            "}",
            "}");
    }

    /// <summary>
    /// A variable begins with null after a call, and the method returns. The null needn't be stored, but the method has to stay in stack traces.
    /// </summary>
    [TestMethod]
    public void NullBetweenCallAndReturn()
    {
        Compile("()V", (code, method) =>
        {
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.AconstNull().Astore0();
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(c);
            method.Name("nothing", 0, b, c);
        }).Cil.Should().Equal(
            "call Lib.work",
            "{",
            "// nothing is in 0",
            "leave L0",
            "L0:",
            "ret",
            "}");
    }

    /// <summary>
    /// All values of a variable are stored in the same place, because the debugger only looks there.
    /// </summary>
    [TestMethod]
    public void VariableWithSeveralStores()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.New(Class("B")).Dup().InvokeSpecial(Method("B", "<init>", "()V")).Astore0();
            code.MarkLabel(a);
            code.Aload0().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            code.New(Class("C")).Dup().InvokeSpecial(Method("C", "<init>", "()V")).Astore0();
            code.Aload0().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            code.Return();
            code.MarkLabel(b);
            method.Name("shape", 0, a, b);
        }).Cil.Should().Equal(
            "newobj B",
            "stloc 0",
            "{",
            "// shape is in 0",
            "ldloc 0",
            "call Lib.use",
            "newobj C",
            "stloc 0",
            "ldloc 0",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret",
            "}");
    }

    /// <summary>
    /// A ghost interface comes as a value type, and the code works with the object in it.
    /// </summary>
    [TestMethod]
    public void ParameterThatIsConverted()
    {
        Compile("(Ljava/lang/CharSequence;I)V", (code, method) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();

            code.MarkLabel(start);
            code.Aload0().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            code.Return();
            code.MarkLabel(end);
            method.Name("text", 0, start, end);
            method.Name("number", 1, start, end);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call CharSequence.GetObject",
            "stloc 0",
            "{",
            "// text is in 0",
            "ldloc 0",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret",
            "}");
    }

    /// <summary>
    /// A parameter that gets a value which doesn't fit its type becomes a local variable.
    /// </summary>
    [TestMethod]
    public void ParameterWithStoredInt()
    {
        Compile("(BLShape;)V", (code, method) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();

            code.MarkLabel(start);
            code.Iload0().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.Sipush(1000).Istore0();
            code.Iload0().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.AconstNull().Astore1();
            code.Return();
            code.MarkLabel(end);
            method.Name("small", 0, start, end);
            method.Name("shape", 1, start, end);
        }).Cil.Should().Equal(
            "ldarg 0",
            "conv.i1",
            "stloc 0",
            "{",
            "// small is in 0",
            "ldloc 0",
            "call Lib.use",
            "ldc.i4 1000",
            "stloc 0",
            "ldloc 0",
            "call Lib.use",
            "ldnull",
            "starg 1",
            "ret",
            "}");
    }

    /// <summary>
    /// The code of a finally block is there twice, and so are its variables.
    /// </summary>
    [TestMethod]
    public void VariableInFaultHandler()
    {
        Compile("(I)I", (code, method) =>
        {
            var start = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();
            var handler = code.DefineLabel();
            var e = code.DefineLabel();
            var g = code.DefineLabel();
            var end = code.DefineLabel();
            var last = code.DefineLabel();

            code.MarkLabel(start);
            code.MarkLabel(a);
            code.Iload0().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.MarkLabel(b);
            code.Iconst1().Istore2();
            code.MarkLabel(c);
            code.Iload2().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.MarkLabel(d);
            code.Goto(end);
            code.MarkLabel(handler);
            code.Astore3();
            code.Iconst1().Istore(4);
            code.MarkLabel(e);
            code.Iload(4).InvokeStatic(Method("Lib", "use", "(I)V"));
            code.MarkLabel(g);
            code.Aload3().Athrow();
            code.MarkLabel(end);
            code.Iload0().Ireturn();
            code.MarkLabel(last);
            method.Name("argument", 0, start, last);
            method.Name("state", 2, c, d);
            method.Name("state", 4, e, g);
            method.Catch(a, b, handler);
        }).Cil.Should().Equal(
            "try",
            "ldarg 0",
            "call Lib.use",
            "leave L0",
            "fault",
            "ldc.i4 1",
            "stloc 0",
            "{",
            "// state is in 0",
            "ldloc 0",
            "call Lib.use",
            "}",
            "endfinally",
            "end",
            "L0:",
            "ldc.i4 1",
            "stloc 1",
            "{",
            "// state is in 1",
            "ldloc 1",
            "call Lib.use",
            "}",
            "ldarg 0",
            "ret");
    }

    /// <summary>
    /// Scopes in .NET have to lie in each other. If those of the class file don't, one of them ends and begins again.
    /// </summary>
    [TestMethod]
    public void ScopesThatOverlap()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.Iconst1().Istore0();
            code.MarkLabel(a);
            code.Iconst2().Istore1();
            code.MarkLabel(b);
            code.Iload0().Iload1().InvokeStatic(Method("Lib", "use", "(II)V"));
            code.MarkLabel(c);
            code.Iload1().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.MarkLabel(d);
            code.Return();
            method.Name("one", 0, a, c);
            method.Name("two", 1, b, d);
        }).Cil.Should().Equal(
            "ldc.i4 1",
            "stloc 0",
            "{",
            "// one is in 0",
            "ldc.i4 2",
            "stloc 1",
            "{",
            "// two is in 1",
            "ldloc 0",
            "ldloc 1",
            "call Lib.use",
            "}",
            "}",
            "{",
            "// two is in 1",
            "ldloc 1",
            "call Lib.use",
            "}",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Entries of the LocalVariableTable that are empty, or that name a local variable that isn't used, are ignored.
    /// </summary>
    [TestMethod]
    public void EntriesThatMakeNoSense()
    {
        Compile("(I)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload0().Istore1();
            code.MarkLabel(a);
            code.AconstNull().Pop();
            code.Return();
            code.MarkLabel(b);
            method.Name("backwards", 1, b, a);
            method.Name("nowhere", 7, a, b);
            method.Name("empty", 1, a, a);
            method.Name("number", 1, a, b);
            method.Name("number", 1, a, b);
        }).Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "{",
            "// number is in 0",
            "ldnull",
            "pop",
            "ret",
            "}");
    }

    /// <summary>
    /// A class file with a wrong name for a variable is malformed. Only this method can't be used then, as with every other error in its code.
    /// </summary>
    [TestMethod]
    public void NameThatIsNoString()
    {
        Compile("(I)I", (code, method) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Istore1();
            code.MarkLabel(start).Iload1().Ireturn();
            code.MarkLabel(end);
            method.Name(Class("java/lang/Object"), 1, start, end);
        }).Error.Should().BeOfType<ClassFormatException>().Which.Message.Should().Match("Name index * in LocalVariableTable has bad constant type*");
    }

    /// <summary>
    /// If a class file gives an int and an object the same name, only one of them can have it.
    /// </summary>
    [TestMethod]
    public void ScopeWithNumberAndObject()
    {
        Compile("(ILjava/lang/Object;)V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Iload0().Istore2();
            code.MarkLabel(a);
            code.Iload2().InvokeStatic(Method("Lib", "use", "(I)V"));
            code.Aload1().Astore2();
            code.Aload2().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            code.Return();
            code.MarkLabel(b);
            method.Name("both", 2, a, b);
        }).Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "{",
            "// both is in 0",
            "ldloc 0",
            "call Lib.use",
            "ldarg 1",
            "stloc 1",
            "ldloc 1",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret",
            "}");
    }

    /// <summary>
    /// The lines of a loop. The scope of a variable begins before the first line that it is in scope for, so that a debugger which stops there shows it.
    /// </summary>
    [TestMethod]
    public void LinesInLoop()
    {
        Compile("(I)I", (code, method) =>
        {
            var start = code.DefineLabel();
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.MarkLabel(start);
            method.Line(1);
            code.Iconst0().Istore1();
            code.MarkLabel(a);
            method.Line(2);
            code.Iload0().Ifle(b);
            method.Line(3);
            code.Iload1().Iload0().Iadd().Istore1();
            method.Line(4);
            code.Iinc(0, -1);
            code.Goto(a);
            code.MarkLabel(b);
            method.Line(5);
            code.Iload1().Ireturn();
            code.MarkLabel(c);
            method.Name("n", 0, start, c);
            method.Name("sum", 1, a, c);
        }).Cil.Should().Equal(
            "// line 1",
            "ldc.i4 0",
            "stloc 0",
            "L0:",
            "{",
            "// sum is in 0",
            "// line 2",
            "ldarg 0",
            "ldc.i4 0",
            "ble L1",
            "// line 3",
            "ldloc 0",
            "ldarg 0",
            "add",
            "stloc 0",
            "// line 4",
            "ldarg 0",
            "ldc.i4 -1",
            "add",
            "starg 0",
            "br L0",
            "L1:",
            "// line 5",
            "ldloc 0",
            "ret",
            "}");
    }

    /// <summary>
    /// A debugger shows the exception that a handler has stored, so the handler can't become a fault handler.
    /// </summary>
    [TestMethod]
    public void NamedExceptionPreventsFaultHandler()
    {
        Compile("()V", (code, method) =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var handler = code.DefineLabel();
            var c = code.DefineLabel();
            var d = code.DefineLabel();

            code.MarkLabel(a);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(b);
            code.Return();
            code.MarkLabel(handler);
            code.Astore0();
            code.MarkLabel(c);
            code.InvokeStatic(Method("Lib", "close", "()V"));
            code.Aload0().Athrow();
            code.MarkLabel(d);
            method.Name("e", 0, c, d);
            method.Catch(a, b, handler);
        }).Cil.Should().Equal(
            "try",
            "call Lib.work",
            "leave L0",
            "catch Exception",
            "ldc.i4 0",
            "call MapException<Exception>",
            "stloc 0",
            "leave L1",
            "end",
            "L0:",
            "ret",
            "L1:",
            "ldloc 0",
            "stloc 1",
            "{",
            "// e is in 1",
            "call Lib.close",
            "ldloc 1",
            "call UnmapException",
            "throw",
            "}");
    }

    /// <summary>
    /// "This" needs no entry, because it is the first argument.
    /// </summary>
    [TestMethod]
    public void ThisHasItsOwnName()
    {
        Compile(AccessFlag.Public, "m", "()V", (code, method) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();

            code.MarkLabel(start);
            code.Aload0().InvokeVirtual(Method("Subject", "close", "()V"));
            code.Return();
            code.MarkLabel(end);
            method.Name("this", 0, start, end);
        }).Cil.Should().Equal(
            "ldarg 0",
            "callvirt Subject.close",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The entries of a LineNumberTable attribute can be in any order (JVMS 4.7.12).
    /// </summary>
    [TestMethod]
    public void LinesInAnyOrder()
    {
        Settings = new() { EmitsSymbols = true };
        Compile("()V", (code, tables) =>
        {
            var first = code.DefineLabel();
            var second = code.DefineLabel();
            var third = code.DefineLabel();

            code.MarkLabel(first).InvokeStatic(Method("Lib", "one", "()V"));
            code.MarkLabel(second).InvokeStatic(Method("Lib", "two", "()V"));
            code.MarkLabel(third).InvokeStatic(Method("Lib", "three", "()V"));
            code.Return();
            tables.Line(30, third);
            tables.Line(10, first);
            tables.Line(20, second);
        }).Cil.Should().Equal(
            "// line 10",
            "call Lib.one",
            "// line 20",
            "call Lib.two",
            "// line 30",
            "call Lib.three",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// If two entries name the same instruction, the last one counts.
    /// </summary>
    [TestMethod]
    public void TwoLinesForSameInstruction()
    {
        Settings = new() { EmitsSymbols = true };
        Compile("()V", (code, tables) =>
        {
            tables.Line(20);
            tables.Line(10);
            code.InvokeStatic(Method("Lib", "one", "()V")).Return();
        }).Cil.Should().Equal(
            "// line 10",
            "call Lib.one",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Without symbols, the lines are only needed for stack traces. So only a method that can throw an exception gets them.
    /// </summary>
    [TestMethod]
    public void LinesForStackTraces()
    {
        Settings = new() { EmitsStackTraceInfo = true };
        foreach (var (writeCode, canThrow) in new (Action<CodeBuilder>, bool)[]
        {
            (code => code.Iload2().Iload2().Iadd().Pop(), false),
            (code => code.Aload0().GetField(Field("Subject", "count", "I")).Pop(), false),
            (code => code.Aload0().Iload2().PutField(Field("Subject", "count", "I")), false),
            (code => code.GetStatic(Field("Subject", "total", "I")).Pop(), false),
            (code => code.Ldc(String("text")).Pop(), false),
            (code => code.Iload2().Iload2().Idiv().Pop(), true),
            (code => code.Aload1().GetField(Field("Subject", "count", "I")).Pop(), true),
            (code => code.Aload1().Iload2().PutField(Field("Subject", "count", "I")), true),
            (code => code.GetStatic(Field("Box", "volatileA", "I")).Pop(), true),
            (code => code.Ldc(Class("Box")).Pop(), true),
            (code => code.Aload0().InvokeVirtual(Method("Subject", "close", "()V")), true),
        })
        {
            Compile(AccessFlag.Public, "m", "(LSubject;I)V", (code, tables) =>
            {
                tables.Line(1);
                writeCode(code);
                code.Return();
            }).Cil.Contains("// line 1").Should().Be(canThrow);
        }
    }

    /// <summary>
    /// The class file has no line for the beginning of the method. Visual Studio can only step into a method if its first instruction has one, so it gets the
    /// next line.
    /// </summary>
    [TestMethod]
    public void FirstInstructionWithoutLine()
    {
        Settings = new() { EmitsSymbols = true };
        Compile("()V", (code, tables) =>
        {
            code.InvokeStatic(Method("Lib", "one", "()V"));
            tables.Line(10);
            code.InvokeStatic(Method("Lib", "two", "()V")).Return();
        }).Cil.Should().Equal(
            "// line 10",
            "// line -1",
            "call Lib.one",
            "// line 10",
            "call Lib.two",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// A value is on the stack when the try block ends. What loads it again afterwards belongs to line 2, not to that of the handler, which stands before it.
    /// </summary>
    [TestMethod]
    public void LineAfterTryBlock()
    {
        Settings = new() { EmitsStackTraceInfo = true };
        Compile("(I)V", (code, method) =>
        {
            var start = code.DefineLabel();
            var end = code.DefineLabel();
            var handler = code.DefineLabel();

            method.Line(1);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            method.Line(2);
            code.MarkLabel(start).Iload0().InvokeStatic(Method("Lib", "get", "(I)I"));
            code.MarkLabel(end).InvokeStatic(Method("Lib", "use", "(I)V")).Return();
            code.MarkLabel(handler);
            method.Line(3);
            code.InvokeStatic(Method("Lib", "close", "()V")).Athrow();
            method.Catch(start, end, handler);
        }).Cil.Should().Equal(
            "// line 1",
            "call Lib.work",
            "try",
            "// line 2",
            "ldarg 0",
            "call Lib.get",
            "stloc 0",
            "leave L0",
            "fault",
            "// line 3",
            "call Lib.close",
            "endfinally",
            "end",
            "L0:",
            "// line 2",
            "ldloc 0",
            "call Lib.use",
            "leave L1",
            "L1:",
            "ret");
    }

}
