using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.CodeAnalysis;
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
        ConstantHandle number = default, bigNumber = default, fraction = default, bigFraction = default, text = default, array = default, field = default, call = default;
        var context = new TestMethodCompilerContext(Link(ClassFileParseOptions.Compiler2, new TestMethodDefinition(AccessFlag.Static, "m", "()V", (code, _) =>
        {
            number = Int(-7);
            bigNumber = Long(1L << 40);
            fraction = Float(1.5f);
            bigFraction = Double(-2.5);
            text = String("text");
            array = Class("[[I");
            field = Field("Lib", "count", "I");
            call = Method("Lib", "work", "()V");
            code.Return();
        })), TypeSystem, new());

        context.GetConstant(number.Slot).Should().Be(number);
        context.GetInt32Bits(number).Should().Be(-7);
        context.GetConstant(bigNumber.Slot).Should().Be(bigNumber);
        context.GetInt64Bits(bigNumber).Should().Be(1L << 40);
        context.GetConstant(fraction.Slot).Should().Be(fraction);
        context.GetInt32Bits(fraction).Should().Be(0x3fc00000);
        context.GetConstant(bigFraction.Slot).Should().Be(bigFraction);
        context.GetInt64Bits(bigFraction).Should().Be(BitConverter.DoubleToInt64Bits(-2.5));
        context.GetConstant(text.Slot).Should().Be(text);
        context.GetConstant(array.Slot).Should().Be(array);
        context.GetConstantName(array).Should().Be("[[I");
        context.GetConstant(field.Slot).Should().Be(field);
        context.GetConstantName(field).Should().Be("count");
        context.GetConstant(call.Slot).Should().Be(call);
        context.GetConstantName(call).Should().Be("work");

        // a long takes two indexes, and the code of a method can contain any number
        context.GetConstant(bigNumber.Slot + 1).IsNil.Should().BeTrue();
        context.GetConstant(0).IsNil.Should().BeTrue();
        context.GetConstant(ushort.MaxValue).IsNil.Should().BeTrue();
    }

    /// <summary>
    /// The class file only has the indexes of the constants that others name. The compiler gets them with their kinds.
    /// </summary>
    [TestMethod]
    public void ConstantsThatOthersName()
    {
        Version = ClassFormatVersion.Java8;
        MethodrefConstantHandle method = default;
        ConstantHandle text = default;
        InvokeDynamicConstantHandle callSite = default;
        var context = new TestMethodCompilerContext(Link(ClassFileParseOptions.Compiler2, new TestMethodDefinition(AccessFlag.Static, "m", "()V", (code, _) =>
        {
            method = Method("Bootstrap", "plain", "()V");
            text = String("text");
            callSite = CallSite("run", "()V", StaticMethodHandle("Bootstrap", "plain", "()V"), text);
            code.InvokeDynamic(callSite, 0, 0).Return();
        })), TypeSystem, new());

        context.GetMethodHandleReference(context.GetBootstrapMethodHandle(callSite)).Should().Be((RefConstantHandle)method);
        context.GetBootstrapArgument(callSite, 0).Should().Be(text);
    }

    /// <summary>
    /// The analyzer needs the classes that a stack map frame names. No class may be loaded while it works, so they are loaded when the class file is
    /// linked. A class that nothing needs isn't loaded at all.
    /// </summary>
    [TestMethod]
    public void ClassesInFramesAreLoaded()
    {
        Version = ClassFormatVersion.Java8;
        ClassConstantHandle classInFrame = default, unusedClass = default;
        var classFile = Link(ClassFileParseOptions.Compiler2, new TestMethodDefinition(AccessFlag.Static, "m", "()V", (code, tables) =>
        {
            classInFrame = Class("Circle");
            unusedClass = Class("Box");

            var target = code.DefineLabel();
            code.AconstNull().Goto(target);
            tables.Frame([], "Circle");
            code.MarkLabel(target).Pop().Return();
        }));

        classFile.GetConstantPoolClassType(classInFrame).Name.Should().Be("Circle");
        classFile.GetConstantPoolClassType(unusedClass).Should().BeNull();
    }

    /// <summary>
    /// Most types of frames can name classes (JVMS 4.7.4). If one of them is read wrongly, the classes in the frames after it aren't found either.
    /// </summary>
    [TestMethod]
    public void ClassesInAllTypesOfFramesAreLoaded()
    {
        const byte Integer = (byte)VerificationTypeInfoKind.Integer, Object = (byte)VerificationTypeInfoKind.Object, Uninitialized = (byte)VerificationTypeInfoKind.Uninitialized;

        Version = ClassFormatVersion.Java8;
        string[] names = ["Circle", "Box", "Derived", "Child", "Lib"];
        ClassConstantHandle[] classes = [];
        var classFile = Link(ClassFileParseOptions.Compiler2, new TestMethodDefinition(AccessFlag.Static, "m", "()V", (code, tables) =>
        {
            classes = names.Select(Class).ToArray();
            var indexes = classes.Select(i => (byte)i.Slot).ToArray();

            // a number of two bytes begins with a 0, because all of them are small
            tables.StackMapTable = [
                0, 7,    // the number of frames
                StackMapTable.LastSameFrame,
                StackMapTable.LastSameLocalsOneStackItemFrame, Object, 0, indexes[0],
                StackMapTable.SameLocalsOneStackItemFrameExtended, 0, 1, Object, 0, indexes[1],
                StackMapTable.LastChopFrame, 0, 1,
                StackMapTable.SameFrameExtended, 0, 1,
                StackMapTable.LastAppendFrame, 0, 1, Integer, Uninitialized, 0, 1, Object, 0, indexes[2],
                StackMapTable.FullFrame, 0, 1, 0, 1, Object, 0, indexes[3], 0, 1, Object, 0, indexes[4],
            ];
            code.Return();
        }));

        classes.Select(i => classFile.GetConstantPoolClassType(i)?.Name).Should().Equal(names);
    }

}
