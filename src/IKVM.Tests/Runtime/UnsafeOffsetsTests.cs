using System;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Linking;
using IKVM.Runtime;
using IKVM.Runtime.Compiler2;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The fields whose offsets a class has asked sun.misc.Unsafe for. The compiler only asks that about classes of the class library, so no other test does.
/// </summary>
[TestClass]
public class UnsafeOffsetsTests
{

    /// <summary>
    /// Finds the field in a class with this static initializer: <c>type = ...; offset = UNSAFE.objectFieldOffset(type.getDeclaredField("next"));</c>
    /// </summary>
    /// <param name="writeType">Writes what pushes the value of the local variable. The builder has the constants for classes.</param>
    /// <param name="usesLocalType">Whether there is a local variable at all, or the value stands directly in the call.</param>
    /// <param name="usesLocalUnsafe">Whether the Unsafe is loaded from a local variable: <c>Unsafe unsafe = UNSAFE;</c></param>
    /// <param name="storesTwice">Whether this follows: <c>offset = 0;</c></param>
    /// <returns>Null if nothing is found.</returns>
    static string FindFieldName(Action<CodeBuilder, TestClassBuilder> writeType, bool usesLocalType = true, bool usesLocalUnsafe = false, bool storesTwice = false)
    {
        return FindFieldNameIn((code, builder) =>
        {
            var constants = builder.Constants;
            var offset = constants.GetOrAddFieldref("Node", "offset", "J");
            if (usesLocalType)
            {
                writeType(code, builder);
                code.Astore0();
            }

            code.GetStatic(constants.GetOrAddFieldref("Node", "UNSAFE", "Lsun/misc/Unsafe;"));
            if (usesLocalUnsafe)
                code.Astore1().Aload1();

            if (usesLocalType)
                code.Aload0();
            else
                writeType(code, builder);

            code.Ldc(constants.GetOrAddString("next"));
            code.InvokeVirtual(constants.GetOrAddMethodref("java/lang/Class", "getDeclaredField", "(Ljava/lang/String;)Ljava/lang/reflect/Field;"));
            code.InvokeVirtual(constants.GetOrAddMethodref("sun/misc/Unsafe", "objectFieldOffset", "(Ljava/lang/reflect/Field;)J"));
            code.PutStatic(offset);
            if (storesTwice)
                code.Lconst0().PutStatic(offset);
        });
    }

    /// <summary>
    /// Finds the field in a class with a certain static initializer.
    /// </summary>
    /// <param name="writeInitializer">Writes the code of the initializer without the return.</param>
    /// <param name="replacedName">The string constant that has another object in its place, as <c>Unsafe.defineAnonymousClass</c> can do it.</param>
    /// <returns>Null if nothing is found.</returns>
    static string FindFieldNameIn(Action<CodeBuilder, TestClassBuilder> writeInitializer, string replacedName = null)
    {
        var builder = new TestClassBuilder("Node");
        builder.AddField(AccessFlag.Static, "UNSAFE", "Lsun/misc/Unsafe;");
        builder.AddField(AccessFlag.Static, "offset", "J");
        builder.AddMethod(AccessFlag.Static, "<clinit>", "()V", 3, 2, (code, _) =>
        {
            writeInitializer(code, builder);
            code.Return();
        });

        object[] replacements = null;
        if (replacedName != null)
        {
            var index = builder.Constants.GetOrAddString(replacedName).Slot;
            replacements = new object[index + 1];
            replacements[index] = "other";
        }

        var loaded = builder.Load(ClassFileParseOptions.Compiler2, replacements);
        var context = new RuntimeByteCodeJavaType.FinishContext(JVM.Context, null, loaded.ClassFile, (RuntimeByteCodeJavaType)loaded.Type, null);
        return UnsafeOffsets.FindFieldName(context, loaded.Type.GetFieldWrapper("offset", "J"));
    }

    /// <summary>
    /// <c>type = Node.class;</c>, or <c>Node.class</c> in the call.
    /// </summary>
    /// <param name="usesLocalType"></param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void ClassLiteral(bool usesLocalType) => FindFieldName((code, builder) => code.Ldc(builder.Class("Node")), usesLocalType).Should().Be("next");

    /// <summary>
    /// <c>UNSAFE == null ? Thread.class : Node.class</c> ends with the constant for the class, but only the running code knows which of the two it was.
    /// </summary>
    /// <param name="usesLocalType"></param>
    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OneOfTwoClasses(bool usesLocalType) => FindFieldName((code, builder) =>
    {
        code.DefineLabel(out var second).DefineLabel(out var end);
        code.GetStatic(builder.Constants.GetOrAddFieldref("Node", "UNSAFE", "Lsun/misc/Unsafe;")).IfNonNull(second);
        code.Ldc(builder.Class("java/lang/Thread")).Goto(end);
        code.MarkLabel(second).Ldc(builder.Class("Node")).MarkLabel(end);
    }, usesLocalType).Should().BeNull();

    /// <summary>
    /// <c>type = Thread.class; if (UNSAFE != null) type = Node.class;</c> The last store into the variable isn't always executed.
    /// </summary>
    [TestMethod]
    public void OtherClassUnderCondition() => FindFieldNameIn((code, builder) =>
    {
        code.DefineLabel(out var end);
        code.Ldc(builder.Class("java/lang/Thread")).Astore0();
        code.GetStatic(builder.Constants.GetOrAddFieldref("Node", "UNSAFE", "Lsun/misc/Unsafe;")).IfNull(end);
        code.Ldc(builder.Class("Node")).Astore0().MarkLabel(end);
        WriteOffset(code, builder, () => code.Aload0(), "next").PutStatic(builder.Constants.GetOrAddFieldref("Node", "offset", "J"));
    }).Should().BeNull();

    /// <summary>
    /// <c>offset = UNSAFE == null ? UNSAFE.objectFieldOffset(Node.class.getDeclaredField("last")) : UNSAFE.objectFieldOffset(Node.class.getDeclaredField("next"));</c>
    /// </summary>
    [TestMethod]
    public void OneOfTwoFields() => FindFieldNameIn((code, builder) =>
    {
        code.DefineLabel(out var second).DefineLabel(out var end);
        code.GetStatic(builder.Constants.GetOrAddFieldref("Node", "UNSAFE", "Lsun/misc/Unsafe;")).IfNonNull(second);
        WriteOffset(code, builder, () => code.Ldc(builder.Class("Node")), "last").Goto(end).MarkLabel(second);
        WriteOffset(code, builder, () => code.Ldc(builder.Class("Node")), "next").MarkLabel(end);
        code.PutStatic(builder.Constants.GetOrAddFieldref("Node", "offset", "J"));
    }).Should().BeNull();

    /// <summary>
    /// The class stores two offsets, and the name in the first statement has been replaced. The first store counts all the same.
    /// </summary>
    [TestMethod]
    public void FirstNameIsReplaced() => FindFieldNameIn((code, builder) =>
    {
        var offset = builder.Constants.GetOrAddFieldref("Node", "offset", "J");
        WriteOffset(code, builder, () => code.Ldc(builder.Class("Node")), "last").PutStatic(offset);
        WriteOffset(code, builder, () => code.Ldc(builder.Class("Node")), "next").PutStatic(offset);
    }, replacedName: "last").Should().BeNull();

    /// <summary>
    /// Writes <c>UNSAFE.objectFieldOffset(type.getDeclaredField(name))</c>.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="builder"></param>
    /// <param name="writeType"></param>
    /// <param name="name"></param>
    /// <returns></returns>
    static CodeBuilder WriteOffset(CodeBuilder code, TestClassBuilder builder, Action writeType, string name)
    {
        code.GetStatic(builder.Constants.GetOrAddFieldref("Node", "UNSAFE", "Lsun/misc/Unsafe;"));
        writeType();
        code.Ldc(builder.Constants.GetOrAddString(name));
        code.InvokeVirtual(builder.Constants.GetOrAddMethodref("java/lang/Class", "getDeclaredField", "(Ljava/lang/String;)Ljava/lang/reflect/Field;"));
        return code.InvokeVirtual(builder.Constants.GetOrAddMethodref("sun/misc/Unsafe", "objectFieldOffset", "(Ljava/lang/reflect/Field;)J"));
    }

    /// <summary>
    /// <c>sun.misc.Unsafe unsafe = UNSAFE;</c> stands before, as in java.util.concurrent.CompletableFuture.
    /// </summary>
    [TestMethod]
    public void UnsafeInLocalVariable() => FindFieldName((code, builder) => code.Ldc(builder.Class("Node")), usesLocalUnsafe: true).Should().Be("next");

    /// <summary>
    /// Only the running code knows which store was the last one.
    /// </summary>
    [TestMethod]
    public void OffsetIsStoredTwice() => FindFieldName((code, builder) => code.Ldc(builder.Class("Node")), storesTwice: true).Should().BeNull();

    /// <summary>
    /// <c>type = (Node)null;</c> names the class as well, but doesn't push it.
    /// </summary>
    [TestMethod]
    public void Cast() => FindFieldName((code, builder) => code.AconstNull().Checkcast(builder.Class("Node"))).Should().BeNull();

    /// <summary>
    /// <c>type = Node.class; type = Thread.class;</c>
    /// </summary>
    [TestMethod]
    public void OtherClassAfterwards() => FindFieldName((code, builder) => code.Ldc(builder.Class("Node")).Astore0().Ldc(builder.Class("java/lang/Thread"))).Should().BeNull();

}
