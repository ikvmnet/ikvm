using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Arrays, and their components.
/// </summary>
[TestClass]
public class ArrayTests : CompilerTestBase
{

    /// <summary>
    /// Stores a component, and loads it again.
    /// </summary>
    /// <typeparam name="T"></typeparam>
    /// <param name="type">The descriptor of the components.</param>
    /// <param name="store"></param>
    /// <param name="load"></param>
    /// <param name="value"></param>
    void CheckComponent<T>(string type, OpCode store, OpCode load, T value)
    {
        var size = type is "J" or "D" ? 2 : 1;
        var method = Compile($"([{type}{type}){type}", code =>
        {
            code.Aload0().Iconst1();
            loadValue(code).OpCode(store);
            code.Aload0().Iconst1().OpCode(load);
            code.OpCode(type switch { "J" => OpCode.Lreturn, "F" => OpCode.Freturn, "D" => OpCode.Dreturn, _ when type.StartsWith("L") => OpCode.Areturn, _ => OpCode.Ireturn });
        }).CreateDelegate<Func<T[], T, T>>();

        var array = new T[3];
        method(array, value).Should().Be(value);
        array.Should().Equal(default!, value, default!);

        CodeBuilder loadValue(CodeBuilder code) => type switch
        {
            "J" => code.Lload1(),
            "F" => code.Fload1(),
            "D" => code.Dload1(),
            _ when type.StartsWith("L") => code.Aload1(),
            _ => code.Iload1(),
        };
    }

    /// <summary>
    /// Every type has its own instructions, except that those for bytes also work with booleans.
    /// </summary>
    [TestMethod]
    public void ComponentsOfEachType()
    {
        CheckComponent("Z", OpCode.Bastore, OpCode.Baload, true);
        CheckComponent("B", OpCode.Bastore, OpCode.Baload, (byte)200);
        CheckComponent("C", OpCode.Castore, OpCode.Caload, 'x');
        CheckComponent("S", OpCode.Sastore, OpCode.Saload, (short)-5);
        CheckComponent("I", OpCode.Iastore, OpCode.Iaload, 100000);
        CheckComponent("J", OpCode.Lastore, OpCode.Laload, 1L << 40);
        CheckComponent("F", OpCode.Fastore, OpCode.Faload, 1.5F);
        CheckComponent("D", OpCode.Dastore, OpCode.Daload, 1.5);
        CheckComponent("Ljava/lang/String;", OpCode.Aastore, OpCode.Aaload, "text");
    }

    /// <summary>
    /// newarray can create an array of every primitive type.
    /// </summary>
    [TestMethod]
    public void NewArrayOfEachPrimitiveType()
    {
        foreach (var (kind, type) in new[]
        {
            (ArrayComponentKind.Boolean, typeof(bool)),
            (ArrayComponentKind.Char, typeof(char)),
            (ArrayComponentKind.Float, typeof(float)),
            (ArrayComponentKind.Double, typeof(double)),
            (ArrayComponentKind.Byte, typeof(byte)),
            (ArrayComponentKind.Short, typeof(short)),
            (ArrayComponentKind.Int, typeof(int)),
            (ArrayComponentKind.Long, typeof(long)),
        })
            Compile("()Ljava/lang/Object;", code => code.Iconst2().Newarray((byte)kind).Areturn()).CreateDelegate<Func<object>>()().Should().BeOfType(type.MakeArrayType());
    }

    /// <summary>
    /// If the class of the components can't be loaded, the runtime does everything with the array.
    /// </summary>
    [TestMethod]
    public void ClassThatCannotBeLoaded()
    {
        Compile("(Ljava/lang/Object;)Ljava/lang/Object;", code => code
            .Iconst1().Anewarray(Class("Lost")).Astore1()
            .Aload1().Iconst0().Aload0().Aastore()
            .Iconst1().Iconst2().Multianewarray(Class("[[LLost;"), 2).Pop()
            .Aload1().Iconst0().Aaload().Areturn()).Cil.Should().Equal(
            "ldc.i4 1",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicNewarray",
            "stloc 0",
            "ldloc 0",
            "ldc.i4 0",
            "ldarg 0",
            "call DynamicAastore",
            "ldc.i4 1",
            "ldc.i4 2",
            "ldc.i4 2",
            "newarr Int32",
            "stloc 1",
            "stloc 2",
            "ldloc 1",
            "ldc.i4 1",
            "ldloc 2",
            "stelem.i4",
            "stloc 2",
            "ldloc 1",
            "ldc.i4 0",
            "ldloc 2",
            "stelem.i4",
            "ldloc 1",
            "ldstr \"[[LLost;\"",
            "call GetDynamicClass",
            "call DynamicMultianewarray",
            "pop",
            "ldloc 0",
            "ldc.i4 0",
            "call DynamicAaload",
            "nop",
            "ret");
    }

    /// <summary>
    /// An array of a ghost interface is an array of objects in .NET, but the runtime has to know what it is in Java.
    /// </summary>
    [TestMethod]
    public void GhostInterface()
    {
        Compile("()V", code => code
            .Iconst1().Anewarray(Class("java/lang/CharSequence")).Pop()
            .Iconst1().Anewarray(Class("[Ljava/lang/CharSequence;")).Pop()
            .Return()).Cil.Should().Equal(
            "ldc.i4 1",
            "ldtoken CharSequence[]",
            "call AnewarrayGhost<Object>",
            "pop",
            "ldc.i4 1",
            "ldtoken CharSequence[][]",
            "call AnewarrayGhost<Object[]>",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The array and the value are always null, but the stack map frames have the types of their declarations. The code that the JIT of .NET Framework makes
    /// of that must not end the process.
    /// </summary>
    [TestMethod]
    public void NullInArrayThatIsNull()
    {
        Version = ClassFormatVersion.Java8;
        var store = Compile("()V", (code, method) =>
        {
            var before = code.DefineLabel();
            var after = code.DefineLabel();

            code.AconstNull().Astore0().AconstNull().Astore1().Goto(before);
            code.MarkLabel(after);
            method.Frame(["[Ljava/lang/Object;", "java/lang/Object"]);
            code.Aload0().Iconst3().Aload1().Aastore().Return();
            code.MarkLabel(before);
            method.Frame(["[Ljava/lang/Object;", "java/lang/Object"]);
            code.InvokeStatic(Method("Lib", "work", "()V")).Goto(after);
        }).CreateDelegate<Action>();

        store.Should().Throw<NullReferenceException>();
    }

}
