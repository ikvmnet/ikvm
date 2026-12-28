using System;
using System.Buffers;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;
using IKVM.CoreLib.Linking;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

/// <summary>
/// What a class file hands over to the verifier and the compiler for a method.
/// </summary>
[TestClass]
public class JvmMethodTests : BytecodeTestBase
{

    /// <summary>
    /// Reads a class file with one method, and gets the method.
    /// </summary>
    /// <param name="options"></param>
    /// <param name="flags"></param>
    /// <param name="name"></param>
    /// <param name="writeCode"></param>
    /// <returns></returns>
    JvmMethod? Read(ClassFileParseOptions options, AccessFlag flags, string name, Action<CodeBuilder, MethodTables> writeCode) => Link(options, new TestMethodDefinition(flags, name, "()V", writeCode, 2, 3)).Methods.Single().JvmMethod;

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
        var method = Read(ClassFileParseOptions.Compiler2 | ClassFileParseOptions.LineNumberTable | ClassFileParseOptions.LocalVariableTable, AccessFlag.Static, "m", WriteMethod)!;

        method.ClassFileVersion.Should().Be(ClassFormatVersion.Java8);
        method.CodeAttribute.MaxStack.Should().Be(2);
        method.CodeAttribute.MaxLocals.Should().Be(3);
        method.CodeAttribute.Code.Length.Should().Be(6);
        method.CodeAttribute.ExceptionTable.Select(i => ((int)i.StartOffset, (int)i.EndOffset, (int)i.HandlerOffset)).Should().Equal((0, 3, 4));
        method.LineNumberTable.Select(i => ((int)i.StartPc, (int)i.LineNumber)).Should().Equal((0, 7), (4, 8));
        method.LocalVariableTable.Select(i => ((int)i.StartPc, (int)i.Length, (int)i.Slot)).Should().Equal((0, 3, 1));
        method.StackMapTable!.Value.IsEmpty.Should().BeFalse();
    }

    /// <summary>
    /// Lines and names of local variables are only read if they are needed.
    /// </summary>
    [TestMethod]
    public void DebuggingInformationIsOptional()
    {
        var method = Read(ClassFileParseOptions.Compiler2, AccessFlag.Static, "m", WriteMethod)!;

        method.LineNumberTable.Should().BeEmpty();
        method.LocalVariableTable.Should().BeEmpty();
    }

    /// <summary>
    /// Before Java 6 a StackMapTable attribute means nothing.
    /// </summary>
    [TestMethod]
    public void StackMapTableSinceJava6()
    {
        Version = ClassFormatVersion.Java5;
        Read(ClassFileParseOptions.Compiler2, AccessFlag.Static, "m", WriteMethod)!.StackMapTable.Should().BeNull();

        Version = ClassFormatVersion.Java6;
        Read(ClassFileParseOptions.Compiler2, AccessFlag.Static, "m", WriteMethod)!.StackMapTable.Should().NotBeNull();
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
        var method = Read(ClassFileParseOptions.Compiler2, flags, name, (code, _) => code.Return())!;

        method.IsStatic.Should().Be(isStatic);
        method.IsConstructor.Should().Be(isConstructor);
        method.IsSynchronized.Should().Be(isSynchronized);
    }

    /// <summary>
    /// The first compiler doesn't need it, so it isn't read then.
    /// </summary>
    [TestMethod]
    public void NothingWithoutOption()
    {
        Read(ClassFileParseOptions.None, AccessFlag.Static, "m", WriteMethod).Should().BeNull();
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
