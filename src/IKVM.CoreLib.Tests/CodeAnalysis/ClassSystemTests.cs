using System;
using System.Buffers;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Tests.Linking;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// What <see cref="IJvmClassSystem{TJvmClass, TJvmClassMethod}"/> gets to know from a class file that has been read for the second compiler.
/// </summary>
[TestClass]
public class ClassSystemTests : BytecodeTestBase
{

    /// <summary>
    /// Reads a class file with one method, and gets the method.
    /// </summary>
    /// <param name="options"></param>
    /// <param name="flags"></param>
    /// <param name="name"></param>
    /// <param name="writeCode"></param>
    /// <returns></returns>
    TestJvmClassMethod Read(ClassFileParseOptions options, AccessFlag flags, string name, Action<CodeBuilder, MethodTables> writeCode) => Link(options, new TestMethodDefinition(flags, name, "()V", writeCode, 2, 3)).Methods.Single() is var method ? new(method) : default;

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
        var method = Read(ClassFileParseOptions.Compiler2 | ClassFileParseOptions.LineNumberTable | ClassFileParseOptions.LocalVariableTable, AccessFlag.Static, "m", WriteMethod);

        TypeSystem.GetVersion(new(method.Method.ClassFile)).Should().Be(ClassFormatVersion.Java8);
        TypeSystem.GetMaxStack(method).Should().Be(2);
        TypeSystem.GetMaxLocals(method).Should().Be(3);
        TypeSystem.GetCode(method).Length.Should().Be(6);
        TypeSystem.GetExceptionTable(method).Select(i => ((int)i.StartOffset, (int)i.EndOffset, (int)i.HandlerOffset)).Should().Equal((0, 3, 4));
        TypeSystem.GetLineNumberTable(method).Select(i => ((int)i.StartPc, (int)i.LineNumber)).Should().Equal((0, 7), (4, 8));
        TypeSystem.GetLocalVariableTable(method).Select(i => ((int)i.StartPc, (int)i.Length, (int)i.Slot)).Should().Equal((0, 3, 1));
        TypeSystem.GetStackMapTable(method)!.Value.IsEmpty.Should().BeFalse();
    }

    /// <summary>
    /// Lines and names of local variables are only read if they are needed.
    /// </summary>
    [TestMethod]
    public void DebuggingInformationIsOptional()
    {
        var method = Read(ClassFileParseOptions.Compiler2, AccessFlag.Static, "m", WriteMethod);

        TypeSystem.GetLineNumberTable(method).Should().BeEmpty();
        TypeSystem.GetLocalVariableTable(method).Should().BeEmpty();
    }

    /// <summary>
    /// Before Java 6 a StackMapTable attribute means nothing.
    /// </summary>
    [TestMethod]
    public void StackMapTableSinceJava6()
    {
        Version = ClassFormatVersion.Java5;
        TypeSystem.GetStackMapTable(Read(ClassFileParseOptions.Compiler2, AccessFlag.Static, "m", WriteMethod)).Should().BeNull();

        Version = ClassFormatVersion.Java6;
        TypeSystem.GetStackMapTable(Read(ClassFileParseOptions.Compiler2, AccessFlag.Static, "m", WriteMethod)).Should().NotBeNull();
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
        var method = Read(ClassFileParseOptions.Compiler2, flags, name, (code, _) => code.Return());

        TypeSystem.IsStatic(method).Should().Be(isStatic);
        TypeSystem.IsConstructor(method).Should().Be(isConstructor);
        TypeSystem.IsSynchronized(method).Should().Be(isSynchronized);
    }

    /// <summary>
    /// The first compiler doesn't need the bytes, so they aren't kept then.
    /// </summary>
    [TestMethod]
    public void NoCodeWithoutOption()
    {
        var method = Read(ClassFileParseOptions.None, AccessFlag.Static, "m", WriteMethod);

        TypeSystem.GetCode(method).IsEmpty.Should().BeTrue();
        TypeSystem.GetStackMapTable(method).Should().BeNull();
    }

    /// <summary>
    /// The constants as the class file has them, and indexes for which there is none.
    /// </summary>
    [TestMethod]
    public void KindsAndValuesOfConstants()
    {
        int number = 0, bigNumber = 0, fraction = 0, bigFraction = 0, text = 0, array = 0, field = 0, call = 0;
        TestJvmClass classFile = new(Link(ClassFileParseOptions.Compiler2, new TestMethodDefinition(AccessFlag.Static, "m", "()V", (code, _) =>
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
        })));

        TypeSystem.GetConstantKind(classFile, number).Should().Be(ConstantKind.Integer);
        TypeSystem.GetInt32Bits(classFile, number).Should().Be(-7);
        TypeSystem.GetConstantKind(classFile, bigNumber).Should().Be(ConstantKind.Long);
        TypeSystem.GetInt64Bits(classFile, bigNumber).Should().Be(1L << 40);
        TypeSystem.GetConstantKind(classFile, fraction).Should().Be(ConstantKind.Float);
        TypeSystem.GetInt32Bits(classFile, fraction).Should().Be(0x3fc00000);
        TypeSystem.GetConstantKind(classFile, bigFraction).Should().Be(ConstantKind.Double);
        TypeSystem.GetInt64Bits(classFile, bigFraction).Should().Be(BitConverter.DoubleToInt64Bits(-2.5));
        TypeSystem.GetConstantKind(classFile, text).Should().Be(ConstantKind.String);
        TypeSystem.GetConstantKind(classFile, array).Should().Be(ConstantKind.Class);
        TypeSystem.GetConstantName(classFile, array).Should().Be("[[I");
        TypeSystem.GetConstantKind(classFile, field).Should().Be(ConstantKind.Fieldref);
        TypeSystem.GetConstantName(classFile, field).Should().Be("count");
        TypeSystem.GetConstantKind(classFile, call).Should().Be(ConstantKind.Methodref);
        TypeSystem.GetConstantName(classFile, call).Should().Be("work");

        // a long takes two indexes, and the code of a method can contain any number
        TypeSystem.GetConstantKind(classFile, bigNumber + 1).Should().Be(ConstantKind.Unknown);
        TypeSystem.GetConstantKind(classFile, 0).Should().Be(ConstantKind.Unknown);
        TypeSystem.GetConstantKind(classFile, ushort.MaxValue).Should().Be(ConstantKind.Unknown);
    }

    /// <summary>
    /// The verifier needs the classes that a stack map frame names. No class may be loaded while it works, so they are loaded when the class file is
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
