using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Which local variables the CIL has, and what is stored in them.
/// </summary>
[TestClass]
public class LocalVariableTests : CompilerTestBase
{

    /// <summary>
    /// A parameter is used for a value that doesn't fit its type.
    /// </summary>
    [TestMethod]
    public void ParameterReusedForOtherType()
    {
        Compile("(Ljava/lang/String;LB;)Ljava/lang/Object;", code => code.Aload1().Astore0().Aload0().Areturn()).Cil.Should().Equal(
            "ldarg 1",
            "stloc 0",
            "ldloc 0",
            "ret");
    }

    /// <summary>
    /// A loop computes a sum in a char parameter.
    /// </summary>
    [TestMethod]
    public void CharParameterWithSum()
    {
        var method = Compile("(CI)I", code =>
        {
            var k = code.DefineLabel();
            var e = code.DefineLabel();

            code.MarkLabel(k);
            code.Iload1().Ifle(e);
            code.Iload0().Bipush(31).Imul().Iload1().Iadd().Istore0();
            code.Iinc(1, -1);
            code.Goto(k);
            code.MarkLabel(e);
            code.Iload0().Ireturn();
        }).CreateDelegate<Func<char, int, int>>();
        method('a', 5).Should().Be(-1513199934);
        method('a', 0).Should().Be(97);
    }

    /// <summary>
    /// A byte parameter gets a number that isn't a byte.
    /// </summary>
    [TestMethod]
    public void ByteParameterWithLargerNumber()
    {
        var method = Compile("(B)I", code =>
        {
            var e = code.DefineLabel();

            code.Iload0().Ifge(e);
            code.Iinc(0, 256);
            code.MarkLabel(e);
            code.Iload0().Ireturn();
        }).CreateDelegate<Func<byte, int>>();
        method(251).Should().Be(251);
        method((byte)3).Should().Be(3);
    }

    /// <summary>
    /// A small parameter stays in its argument if the code doesn't store another number in it.
    /// </summary>
    [TestMethod]
    public void OnlyChangedSmallParameterBecomesLocalVariable()
    {
        Compile("(SCI)I", code =>
        {
            var a = code.DefineLabel();

            code.Iload2().Ifeq(a);
            code.Iload2().Istore0();
            code.MarkLabel(a);
            code.Iload0().Iload1().Iadd().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "stloc 0",
            "ldarg 2",
            "brfalse L0",
            "ldarg 2",
            "stloc 0",
            "L0:",
            "ldloc 0",
            "ldarg 1",
            "add",
            "ret");
    }

    /// <summary>
    /// The same local variable of the JVM is one of .NET for each type.
    /// </summary>
    [TestMethod]
    public void VariablesOfSameTypeAreShared()
    {
        Compile("(I)V", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();
            var c = code.DefineLabel();

            code.Iconst1().Istore1();
            code.Iload0().Ifeq(a);
            code.Iinc(1, 1);
            code.MarkLabel(a);
            code.Iload1().InvokeStatic(Method("Lib", "say", "(I)V"));
            code.Bipush(7).Istore1();
            code.Iload0().Ifeq(b);
            code.Iinc(1, 1);
            code.MarkLabel(b);
            code.Iload1().InvokeStatic(Method("Lib", "say", "(I)V"));
            code.Ldc(String("x")).Astore1();
            code.Iload0().Ifeq(c);
            code.AconstNull().Astore1();
            code.MarkLabel(c);
            code.Aload1().InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"));
            code.Return();
        }).Cil.Should().Equal(
            "ldc.i4 1",
            "stloc 0",
            "ldarg 0",
            "brfalse L0",
            "ldloc 0",
            "ldc.i4 1",
            "add",
            "stloc 0",
            "L0:",
            "ldloc 0",
            "call Lib.say",
            "ldc.i4 7",
            "stloc 0",
            "ldarg 0",
            "brfalse L1",
            "ldloc 0",
            "ldc.i4 1",
            "add",
            "stloc 0",
            "L1:",
            "ldloc 0",
            "call Lib.say",
            "ldstr \"x\"",
            "stloc 1",
            "ldarg 0",
            "brfalse L2",
            "ldnull",
            "stloc 1",
            "L2:",
            "ldloc 1",
            "call Lib.say",
            "leave L3",
            "L3:",
            "ret");
    }

    /// <summary>
    /// Two new objects in the same local variable of the JVM don't share one of .NET. The JIT only knows the exact class of what is in a local
    /// variable if a single instruction stores into it.
    /// </summary>
    [TestMethod]
    public void NewObjectHasLocalVariableOfItsOwn()
    {
        Compile("()V", code =>
        {
            for (var i = 0; i < 2; i++)
            {
                code.New(Class("Subject")).Dup().InvokeSpecial(Method("Subject", "<init>", "()V")).Astore0();
                code.Aload0().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            }

            for (var i = 0; i < 2; i++)
            {
                code.InvokeStatic(Method("Lib", "make", "()Ljava/lang/Object;")).Astore0();
                code.Aload0().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            }

            code.Return();
        }).Cil.Should().Equal(
            "newobj Subject",
            "stloc 0",
            "ldloc 0",
            "call Lib.use",
            "newobj Subject",
            "stloc 1",
            "ldloc 1",
            "call Lib.use",
            "call Lib.make",
            "stloc 2",
            "ldloc 2",
            "call Lib.use",
            "call Lib.make",
            "stloc 2",
            "ldloc 2",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// A variable that begins with null has it already, so that the only store is that of the object.
    /// </summary>
    [TestMethod]
    public void FirstNullIsNotStored()
    {
        var method = Compile("(I)Ljava/lang/Object;", code =>
        {
            var end = code.DefineLabel();
            code.AconstNull().Astore1();
            code.Iload0().Ifeq(end);
            code.New(Class("Subject")).Dup().InvokeSpecial(Method("Subject", "<init>", "()V")).Astore1();
            code.MarkLabel(end);
            code.Aload1().Areturn();
        });

        method.Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "newobj Subject",
            "stloc 0",
            "L0:",
            "ldloc 0",
            "ret");

        var run = method.CreateDelegate<Func<int, object>>();
        run(0).Should().BeNull();
        run(1).Should().NotBeNull();
    }

    /// <summary>
    /// The variable before shares a local variable of .NET with this one, and has left an object there, so null has to be stored.
    /// </summary>
    [TestMethod]
    public void NullAfterOtherVariableIsStored()
    {
        var method = Compile("(I)Ljava/lang/Object;", code =>
        {
            var end = code.DefineLabel();
            code.InvokeStatic(Method("Lib", "make", "()Ljava/lang/Object;")).Astore1();
            code.Aload1().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            code.AconstNull().Astore1();
            code.Iload0().Ifeq(end);
            code.InvokeStatic(Method("Lib", "make", "()Ljava/lang/Object;")).Astore1();
            code.MarkLabel(end);
            code.Aload1().Areturn();
        });

        method.Cil.Should().Equal(
            "call Lib.make",
            "stloc 0",
            "ldloc 0",
            "call Lib.use",
            "ldnull",
            "stloc 0",
            "ldarg 0",
            "brfalse L0",
            "call Lib.make",
            "stloc 0",
            "L0:",
            "ldloc 0",
            "ret");

        var run = method.CreateDelegate<Func<int, object>>();
        run(0).Should().BeNull();
        run(1).Should().NotBeNull();
    }

    /// <summary>
    /// In a loop the variable can have another value already, so null has to be stored.
    /// </summary>
    [TestMethod]
    public void NullInLoopIsStored()
    {
        Compile("(I)Ljava/lang/Object;", code =>
        {
            var next = code.DefineLabel();
            var skip = code.DefineLabel();
            code.MarkLabel(next);
            code.AconstNull().Astore1();
            code.Iinc(0, -1);
            code.Iload0().Ifne(skip);
            code.InvokeStatic(Method("Lib", "make", "()Ljava/lang/Object;")).Astore1();
            code.MarkLabel(skip);
            code.Iload0().Ifgt(next);
            code.Aload1().Areturn();
        }).Cil.Should().Equal(
            "L0:",
            "ldnull",
            "stloc 0",
            "ldarg 0",
            "ldc.i4 -1",
            "add",
            "starg 0",
            "ldarg 0",
            "brtrue L1",
            "call Lib.make",
            "stloc 0",
            "L1:",
            "ldarg 0",
            "ldc.i4 0",
            "bgt L0",
            "ldloc 0",
            "ret");
    }

    /// <summary>
    /// If nothing is written for a store of null, the call before it is the last thing that is executed. The method has to stay in stack traces.
    /// </summary>
    [TestMethod]
    public void CallBeforeNullThatNobodyNeeds()
    {
        Compile("()V", code => code.InvokeStatic(Method("Lib", "work", "()V")).AconstNull().Astore0().Return()).Cil.Should().Equal(
            "call Lib.work",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// A value that no instruction loads is dropped.
    /// </summary>
    [TestMethod]
    public void UnusedVariableIsNotStored()
    {
        Compile("(I)V", code => code.Iload0().Istore1().Iload0().Iconst1().Iadd().Istore1().Return()).Cil.Should().Equal(
            "ldarg 0",
            "pop",
            "ldarg 0",
            "ldc.i4 1",
            "add",
            "pop",
            "ret");
    }

    /// <summary>
    /// It isn't incremented, either.
    /// </summary>
    [TestMethod]
    public void UnusedParameterIsNotConverted()
    {
        Compile("(Ljava/lang/CharSequence;I)V", code => code.Iinc(1, 5).Return()).Cil.Should().Equal(
            "ret");
    }

    /// <summary>
    /// A nop isn't written, so the branch over it leads to the next instruction.
    /// </summary>
    [TestMethod]
    public void BranchOverNop()
    {
        Compile("(I)V", code =>
        {
            var a = code.DefineLabel();

            code.Iconst1().Iload0().Ifeq(a);
            code.Nop();
            code.MarkLabel(a);
            code.Pop();
            code.Return();
        }).Cil.Should().Equal(
            "ldc.i4 1",
            "ldarg 0",
            "pop",
            "pop",
            "ret");
    }

    /// <summary>
    /// <c>return count++</c>. "This" doesn't have to be stored, because it can be loaded again.
    /// </summary>
    [TestMethod]
    public void IncrementOfFieldOfThis()
    {
        Compile(AccessFlag.Public, "m", "()I", (code, _) => code
            .Aload0().Dup().GetField(Field("Subject", "count", "I")).DupX1().Iconst1().Iadd().PutField(Field("Subject", "count", "I"))
            .Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "ldfld Subject.count",
            "stloc 0",
            "pop",
            "ldloc 0",
            "ldarg 0",
            "ldloc 0",
            "ldc.i4 1",
            "add",
            "stfld Subject.count",
            "ret");
    }

    /// <summary>
    /// The same with another object, which has to be stored.
    /// </summary>
    [TestMethod]
    public void IncrementOfFieldOfOtherObject()
    {
        Compile("(LBox;)I", code => code
            .Aload0().Dup().GetField(Field("Box", "count", "I")).DupX1().Iconst1().Iadd().PutField(Field("Box", "count", "I"))
            .Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "ldfld Box.count",
            "stloc 0",
            "stloc 1",
            "ldloc 0",
            "ldloc 1",
            "ldloc 0",
            "ldc.i4 1",
            "add",
            "stfld Box.count",
            "ret");
    }

    /// <summary>
    /// If the code stores in local variable 0, it isn't certain to be "this".
    /// </summary>
    [TestMethod]
    public void IncrementOfFieldIfLocal0Changes()
    {
        Compile(AccessFlag.Public, "m", "()I", (code, _) => code
            .Aload0().Dup().GetField(Field("Subject", "count", "I")).DupX1().Iconst1().Iadd().PutField(Field("Subject", "count", "I"))
            .AconstNull().Astore0()
            .Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "ldfld Subject.count",
            "stloc 0",
            "stloc 1",
            "ldloc 0",
            "ldloc 1",
            "ldloc 0",
            "ldc.i4 1",
            "add",
            "stfld Subject.count",
            "ldnull",
            "starg 0",
            "ret");
    }

    /// <summary>
    /// A program stores null so that the object can be collected. Code that isn't optimized keeps everything alive that is in a local
    /// variable.
    /// </summary>
    [TestMethod]
    public void NullReleasesObject()
    {
        Compile("(Ljava/lang/Object;)V", code => code
            .Aload0().InvokeStatic(Method("Lib", "same", "(Ljava/lang/Object;)Ljava/lang/Object;")).Astore1()
            .AconstNull().Astore0()
            .Aload1().InvokeStatic(Method("Lib", "same", "(Ljava/lang/Object;)Ljava/lang/Object;")).Pop()
            .AconstNull().Astore1()
            .InvokeStatic(Method("Lib", "work", "()V"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "call Lib.same",
            "stloc 0",
            "ldnull",
            "starg 0",
            "ldloc 0",
            "call Lib.same",
            "pop",
            "ldnull",
            "stloc 0",
            "call Lib.work",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Nobody loads the last object, so it isn't stored, and the one before it is still there.
    /// </summary>
    [TestMethod]
    public void NullReleasesObjectOfEarlierStore()
    {
        Compile("()V", code => code
            .InvokeStatic(Method("Lib", "make", "()Ljava/lang/Object;")).Astore0()
            .Aload0().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"))
            .InvokeStatic(Method("Lib", "makeB", "()LB;")).Astore0()
            .AconstNull().Astore0()
            .Return()).Cil.Should().Equal(
            "call Lib.make",
            "stloc 0",
            "ldloc 0",
            "call Lib.use",
            "call Lib.makeB",
            "pop",
            "ldnull",
            "stloc 0",
            "ret");
    }

    /// <summary>
    /// There is nothing to release after a number, or if nothing was stored before.
    /// </summary>
    [TestMethod]
    public void NullAfterNumber()
    {
        Compile("()I", code => code
            .InvokeStatic(Method("Lib", "next", "()I")).Istore0()
            .Iload0().AconstNull().Astore0()
            .AconstNull().Astore1()
            .Ireturn()).Cil.Should().Equal(
            "call Lib.next",
            "stloc 0",
            "ldloc 0",
            "ret");
    }

    /// <summary>
    /// Nothing but null is ever stored in the local variable, although the stack map frame has the type of its declaration.
    /// </summary>
    [TestMethod]
    public void OnlyNullIsStored()
    {
        Version = ClassFormatVersion.Java8;
        Compile("(I)Ljava/lang/Object;", (code, method) =>
        {
            var next = code.DefineLabel();

            code.AconstNull().Astore1().Iload0().Ifeq(next);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(next);
            method.Frame([StackMapType.Int, "java/lang/Object"]);
            code.Aload1().Areturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "call Lib.work",
            "L0:",
            "ldnull",
            "ret");
    }

    /// <summary>
    /// The first parameter isn't used, the second one becomes a local variable.
    /// </summary>
    [TestMethod]
    public void UnusedParameterAndChangedParameter()
    {
        var method = Compile("(SS)I", code =>
        {
            var a = code.DefineLabel();

            code.Iload1().Ifeq(a);
            code.Ldc(Int(100000)).Istore1();
            code.MarkLabel(a);
            code.Iload1().Ireturn();
        }).CreateDelegate<Func<short, short, int>>();
        method((short)3, (short)5).Should().Be(100000);
        method((short)3, (short)0).Should().Be(0);
    }

    /// <summary>
    /// A constant or "this" is pushed again instead of being stored meanwhile.
    /// </summary>
    [TestMethod]
    public void ConstantsAreRepeated()
    {
        Compile("(I)V", code => code
            .Iload0().Iconst3().DupX1().InvokeStatic(Method("Lib", "use", "(III)V"))
            .Iload0().Ldc2W(Long(5)).Dup2X1().InvokeStatic(Method("Lib", "use", "(JIJ)V"))
            .Iload0().AconstNull().Swap().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;I)V"))
            .Iload0().Ldc(String("word")).Swap().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;I)V"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldc.i4 3",
            "pop",
            "stloc 0",
            "ldc.i4 3",
            "ldloc 0",
            "ldc.i4 3",
            "call Lib.use",
            "ldarg 0",
            "ldc.i8 5",
            "pop",
            "stloc 0",
            "ldc.i8 5",
            "ldloc 0",
            "ldc.i8 5",
            "call Lib.use",
            "ldarg 0",
            "ldnull",
            "pop",
            "stloc 0",
            "ldnull",
            "ldloc 0",
            "call Lib.use",
            "ldarg 0",
            "ldstr \"word\"",
            "stloc 1",
            "stloc 0",
            "ldloc 1",
            "ldloc 0",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// Nothing is left of the lines of the method that was compiled before.
    /// </summary>
    [TestMethod]
    public void LinesOfFormerMethod()
    {
        // lines, many of them
        Settings = new() { EmitsSymbols = true };
        Compile("()V", (code, method) =>
        {
            method.Line(1);
            code.Nop();
            method.Line(2);
            code.Nop();
            method.Line(3);
            code.Nop();
            method.Line(4);
            code.Nop();
            method.Line(5);
            code.Nop();
            method.Line(6);
            code.Return();
        }).Cil.Should().Equal(
            "// line 1",
            "// line 2",
            "// line 3",
            "// line 4",
            "// line 5",
            "// line 6",
            "ret");

        // and then a method with only one: nothing is left of the others
        Settings = new() { EmitsSymbols = true };
        Compile("()V", (code, method) =>
        {
            method.Line(7);
            code.Nop();
            code.Nop();
            code.Nop();
            code.Nop();
            code.Nop();
            code.Return();
        }).Cil.Should().Equal(
            "// line 7",
            "ret");
    }

    /// <summary>
    /// In a method of a ghost interface, "this" is the address of a value that holds the object. It is stored as an object, because dup_x1 needs it twice.
    /// </summary>
    [TestMethod]
    public void ThisInGhostInterface()
    {
        ClassName = "java/lang/CharSequence";
        Compile(AccessFlag.Public, "m", "(I)V", (code, _) => code
            .Aload0().Iload1().DupX1().InvokeStatic(Method("Lib", "use", "(ILjava/lang/Object;I)V"))
            .Return()).Cil.Should().Equal(
            "ldarg 0",
            "ldfld CharSequence.__ref",
            "stloc 0",
            "ldloc 0",
            "ldarg 1",
            "stloc 1",
            "pop",
            "ldloc 1",
            "ldloc 0",
            "ldloc 1",
            "call Lib.use",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// A small parameter can get any int, although its .NET type can't hold it.
    /// </summary>
    [TestMethod]
    public void SmallParametersCanBeSetToAnyInt()
    {
        getMethod("Z").CreateDelegate<Func<bool, int, int>>()(true, 100000).Should().Be(100000);
        getMethod("Z").CreateDelegate<Func<bool, int, int>>()(true, 0).Should().Be(1);
        getMethod("B").CreateDelegate<Func<byte, int, int>>()(253, 100000).Should().Be(100000);
        getMethod("B").CreateDelegate<Func<byte, int, int>>()(253, 0).Should().Be(-3);
        getMethod("C").CreateDelegate<Func<char, int, int>>()('a', 100000).Should().Be(100000);
        getMethod("C").CreateDelegate<Func<char, int, int>>()('a', 0).Should().Be(97);
        getMethod("S").CreateDelegate<Func<short, int, int>>()(7, 100000).Should().Be(100000);
        getMethod("S").CreateDelegate<Func<short, int, int>>()(7, 0).Should().Be(7);

        CompiledMethod getMethod(string type) => Compile($"({type}I)I", code =>
        {
            var end = code.DefineLabel();

            code.Iload1().Ifeq(end);
            code.Iload1().Istore0();
            code.MarkLabel(end).Iload0().Ireturn();
        });
    }

    /// <summary>
    /// Local variables above 3 have no opcodes of their own, and those above 255 need the prefix wide.
    /// </summary>
    /// <param name="index"></param>
    [TestMethod]
    [DataRow(4)]
    [DataRow(300)]
    public void LocalVariablesWithHighIndex(int index)
    {
        var local = (ushort)index;
        const int LocalCount = 310;
        Compile("(I)I", code => code.Iload0().Istore(local).Iinc(local, 1000).Iload(local).Ireturn(), maxLocals: LocalCount).CreateDelegate<Func<int, int>>()(5).Should().Be(1005);
        Compile("(J)J", code => code.Lload0().Lstore(local).Lload(local).Lreturn(), maxLocals: LocalCount).CreateDelegate<Func<long, long>>()(5).Should().Be(5);
        Compile("(F)F", code => code.Fload0().Fstore(local).Fload(local).Freturn(), maxLocals: LocalCount).CreateDelegate<Func<float, float>>()(5).Should().Be(5);
        Compile("(D)D", code => code.Dload0().Dstore(local).Dload(local).Dreturn(), maxLocals: LocalCount).CreateDelegate<Func<double, double>>()(5).Should().Be(5);
        Compile("(Ljava/lang/String;)Ljava/lang/String;", code => code.Aload0().Astore(local).Aload(local).Areturn(), maxLocals: LocalCount).CreateDelegate<Func<string, string>>()("text").Should().Be("text");
    }

    /// <summary>
    /// The second local variable of a long gets a value of its own when the long isn't needed any more.
    /// </summary>
    [TestMethod]
    public void SecondHalfOfLongIsReused()
    {
        var method = Compile("(JI)I", code => code.Lload0().Lstore3().Lload3().L2i().Iload2().Istore(4).Iload(4).Iadd().Ireturn());
        method.CreateDelegate<Func<long, int, int>>()(40, 2).Should().Be(42);
    }

    /// <summary>
    /// If something else is stored in the variable as well, the JIT doesn't know the class of the object, so the variable shares its local variable with others.
    /// Code that isn't optimized would keep each of the objects alive otherwise.
    /// </summary>
    [TestMethod]
    public void VariableWithOtherValueThanNewObjectIsShared()
    {
        Compile("()V", code =>
        {
            for (var i = 0; i < 2; i++)
            {
                var end = code.DefineLabel();
                code.InvokeStatic(Method("Lib", "make", "()Ljava/lang/Object;")).Astore0();
                code.Aload0().IfNonNull(end);
                code.New(Class("java/lang/Object")).Dup().InvokeSpecial(Method("java/lang/Object", "<init>", "()V")).Astore0();
                code.MarkLabel(end);
                code.Aload0().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            }

            code.Return();
        }).Locals.Should().HaveCount(1);
    }

    /// <summary>
    /// Only the first new objects of a method get a local variable of their own. With many of them, the JIT needs a large stack frame, and gives up in the end.
    /// </summary>
    [TestMethod]
    public void ManyNewObjectsShareLocalVariable()
    {
        Compile("()V", code =>
        {
            for (var i = 0; i < 200; i++)
            {
                code.New(Class("Subject")).Dup().InvokeSpecial(Method("Subject", "<init>", "()V")).Astore0();
                code.Aload0().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            }

            code.Return();
        }).Locals.Should().HaveCount(51);
    }

    /// <summary>
    /// <c>{ Subject a = null; if (b) a = new Subject(); use(a); } { Subject c = null; ... }</c>. Null and the new object are values of one variable, which has a local
    /// variable of its own then.
    /// </summary>
    [TestMethod]
    public void NullOrNewObjectHasLocalVariableOfItsOwn()
    {
        Compile("(I)V", code =>
        {
            for (var i = 0; i < 2; i++)
            {
                var end = code.DefineLabel();
                code.AconstNull().Astore1();
                code.Iload0().Ifeq(end);
                code.New(Class("Subject")).Dup().InvokeSpecial(Method("Subject", "<init>", "()V")).Astore1();
                code.MarkLabel(end);
                code.Aload1().InvokeStatic(Method("Lib", "use", "(Ljava/lang/Object;)V"));
            }

            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "newobj Subject",
            "stloc 0",
            "L0:",
            "ldloc 0",
            "call Lib.use",
            "ldnull",
            "stloc 1",
            "ldarg 0",
            "brfalse L1",
            "newobj Subject",
            "stloc 1",
            "L1:",
            "ldloc 1",
            "call Lib.use",
            "leave L2",
            "L2:",
            "ret");
    }

    /// <summary>
    /// <c>Object unused = i != 0 ? make() : null;</c> The other path leads to the store with an object, so the store has to be there.
    /// </summary>
    [TestMethod]
    public void NullOfOneOfTwoPathsThatNobodyNeeds()
    {
        var method = Compile("(I)I", code =>
        {
            var isNull = code.DefineLabel();
            var store = code.DefineLabel();
            code.Iload0().Ifeq(isNull);
            code.InvokeStatic(Method("Lib", "make", "()Ljava/lang/Object;")).Goto(store);
            code.MarkLabel(isNull);
            code.AconstNull();
            code.MarkLabel(store);
            code.Astore1();
            code.Iload0().Ireturn();
        });

        var run = method.CreateDelegate<Func<int, int>>();
        run(0).Should().Be(0);
        run(1).Should().Be(1);
    }

}
