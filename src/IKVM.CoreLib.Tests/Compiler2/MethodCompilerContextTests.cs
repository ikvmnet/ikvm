using System;
using System.Buffers;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// What a context gets to know from a class file that has been read for the second compiler.
/// </summary>
[TestClass]
public class MethodCompilerContextTests : BytecodeTestBase
{

    /// <summary>
    /// Reads a class file with one method, and gets the method.
    /// </summary>
    /// <param name="options"></param>
    /// <param name="flags"></param>
    /// <param name="name"></param>
    /// <param name="writeCode"></param>
    /// <returns></returns>
    (TestMethodCompilerContext Context, TestJvmClassMethod Method) Read(ClassFileParseOptions options, AccessFlag flags, string name, Action<CodeBuilder, MethodTables> writeCode)
    {
        var definition = new TestMethodDefinition(flags, name, "()V", writeCode, 2, 3);
        var classFile = Link(options, definition);
        var (method, member) = GetMethod(classFile, definition);
        return (new(classFile, TypeSystem, new()), new(method, member));
    }

    /// <summary>
    /// Writes a call in a try block with all tables that a method can have.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="tables"></param>
    void WriteMethod(CodeBuilder code, MethodTables tables)
    {
        var start = code.DefineLabel();
        var end = code.DefineLabel();
        var handler = code.DefineLabel();

        tables.Line(7);
        code.MarkLabel(start).InvokeStatic(Method("Lib", "work", "()V"));
        code.MarkLabel(end).Return();

        tables.Line(8);
        tables.Frame([], "java/lang/Throwable");
        code.MarkLabel(handler).Pop().Return();

        tables.Name("number", 1, start, end);
        tables.Catch(start, end, handler);
    }

    /// <summary>
    /// Everything that the Code attribute contains.
    /// </summary>
    [TestMethod]
    public void PartsOfCode()
    {
        Version = ClassFormatVersion.Java8;
        var (context, method) = Read(ClassFileParseOptions.Compiler2 | ClassFileParseOptions.LineNumberTable | ClassFileParseOptions.LocalVariableTable, AccessFlag.Static, "m", WriteMethod);

        context.Version.Should().Be(ClassFormatVersion.Java8);
        context.GetMaxStack(method).Should().Be(2);
        context.GetMaxLocals(method).Should().Be(3);
        context.GetCode(method).Length.Should().Be(6);
        context.GetExceptionTable(method).Select(i => ((int)i.StartOffset, (int)i.EndOffset, (int)i.HandlerOffset)).Should().Equal((0, 3, 4));
        context.GetLineNumberTable(method).Select(i => ((int)i.StartPc, (int)i.LineNumber)).Should().Equal((0, 7), (4, 8));
        context.GetLocalVariableTable(method).Select(i => ((int)i.StartPc, (int)i.Length, (int)i.Slot)).Should().Equal((0, 3, 1));
        context.GetStackMapTable(method)!.Value.IsEmpty.Should().BeFalse();
    }

    /// <summary>
    /// Lines and names of local variables are only read if they are needed.
    /// </summary>
    [TestMethod]
    public void DebuggingInformationIsOptional()
    {
        var (context, method) = Read(ClassFileParseOptions.Compiler2, AccessFlag.Static, "m", WriteMethod);

        context.GetLineNumberTable(method).Should().BeEmpty();
        context.GetLocalVariableTable(method).Should().BeEmpty();
    }

    /// <summary>
    /// Before Java 6 a StackMapTable attribute means nothing.
    /// </summary>
    [TestMethod]
    public void StackMapTableSinceJava6()
    {
        Version = ClassFormatVersion.Java5;
        HasStackMapTable().Should().BeFalse();

        Version = ClassFormatVersion.Java6;
        HasStackMapTable().Should().BeTrue();

        bool HasStackMapTable()
        {
            var (context, method) = Read(ClassFileParseOptions.Compiler2, AccessFlag.Static, "m", WriteMethod);
            return context.GetStackMapTable(method) != null;
        }
    }

    /// <summary>
    /// What the compiler has to know about the method itself.
    /// </summary>
    /// <param name="flags"></param>
    /// <param name="name"></param>
    /// <param name="isStatic"></param>
    /// <param name="isConstructor"></param>
    /// <param name="isSynchronized"></param>
    [TestMethod]
    [DataRow(AccessFlag.Public, "m", false, false, false)]
    [DataRow(AccessFlag.Static, "m", true, false, false)]
    [DataRow(AccessFlag.Static, "<clinit>", true, false, false)]
    [DataRow(AccessFlag.Public, "<init>", false, true, false)]
    [DataRow(AccessFlag.Static | AccessFlag.Synchronized, "m", true, false, true)]
    public void KindOfMethod(AccessFlag flags, string name, bool isStatic, bool isConstructor, bool isSynchronized)
    {
        var (context, method) = Read(ClassFileParseOptions.Compiler2, flags, name, (code, _) => code.Return());

        context.IsStatic(method).Should().Be(isStatic);
        context.IsConstructor(method).Should().Be(isConstructor);
        context.IsSynchronized(method).Should().Be(isSynchronized);
    }

    /// <summary>
    /// The first compiler doesn't need the bytes, so they aren't kept then.
    /// </summary>
    [TestMethod]
    public void NoCodeWithoutOption()
    {
        var (context, method) = Read(ClassFileParseOptions.None, AccessFlag.Static, "m", WriteMethod);

        context.GetCode(method).IsEmpty.Should().BeTrue();
        context.GetStackMapTable(method).Should().BeNull();
    }

    /// <summary>
    /// The constants as the class file has them, and indexes for which there is none.
    /// </summary>
    [TestMethod]
    public void KindsAndValuesOfConstants()
    {
        int number = 0, bigNumber = 0, fraction = 0, bigFraction = 0, text = 0, array = 0, field = 0, call = 0;
        var context = new TestMethodCompilerContext(Link(ClassFileParseOptions.Compiler2, new TestMethodDefinition(AccessFlag.Static, "m", "()V", (code, _) =>
        {
            number = Int(-7).Slot;
            bigNumber = Long(1L << 40).Slot;
            fraction = Float(1.5f).Slot;
            bigFraction = Double(-2.5).Slot;
            text = String("text").Slot;
            array = Class("[[I").Slot;
            field = Field("Lib", "count", "I").Slot;
            call = Method("Lib", "work", "()V").Slot;
            code.Return();
        })), TypeSystem, new());

        context.GetConstantKind(number).Should().Be(ConstantKind.Integer);
        context.GetInt32Bits(number).Should().Be(-7);
        context.GetConstantKind(bigNumber).Should().Be(ConstantKind.Long);
        context.GetInt64Bits(bigNumber).Should().Be(1L << 40);
        context.GetConstantKind(fraction).Should().Be(ConstantKind.Float);
        context.GetInt32Bits(fraction).Should().Be(0x3fc00000);
        context.GetConstantKind(bigFraction).Should().Be(ConstantKind.Double);
        context.GetInt64Bits(bigFraction).Should().Be(BitConverter.DoubleToInt64Bits(-2.5));
        context.GetConstantKind(text).Should().Be(ConstantKind.String);
        context.GetConstantKind(array).Should().Be(ConstantKind.Class);
        context.GetConstantName(array).Should().Be("[[I");
        context.GetConstantKind(field).Should().Be(ConstantKind.Fieldref);
        context.GetConstantName(field).Should().Be("count");
        context.GetConstantKind(call).Should().Be(ConstantKind.Methodref);
        context.GetConstantName(call).Should().Be("work");

        // a long takes two indexes, and the code of a method can contain any number
        context.GetConstantKind(bigNumber + 1).Should().Be(ConstantKind.Unknown);
        context.GetConstantKind(0).Should().Be(ConstantKind.Unknown);
        context.GetConstantKind(ushort.MaxValue).Should().Be(ConstantKind.Unknown);
    }

    /// <summary>
    /// The analyzer needs the classes that a stack map frame names. No class may be loaded while it works, so they are loaded when the class file is
    /// linked. A class that nothing needs isn't loaded at all.
    /// </summary>
    [TestMethod]
    public void ClassesInFramesAreLoaded()
    {
        Version = ClassFormatVersion.Java8;
        int classInFrame = 0, unusedClass = 0;
        var classFile = Link(ClassFileParseOptions.Compiler2, new TestMethodDefinition(AccessFlag.Static, "m", "()V", (code, tables) =>
        {
            classInFrame = Class("Circle").Slot;
            unusedClass = Class("Box").Slot;

            var target = code.DefineLabel();
            code.AconstNull().Goto(target);
            tables.Frame([], "Circle");
            code.MarkLabel(target).Pop().Return();
        }));

        classFile.GetConstantPoolClassType(classInFrame).Name.Should().Be("Circle");
        classFile.GetConstantPoolClassType(unusedClass).Should().BeNull();
    }

}
