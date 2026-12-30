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
    /// <param name="usesLocalUnsafe">Whether the Unsafe is loaded from a local variable: <c>Unsafe unsafe = UNSAFE;</c></param>
    /// <param name="storesTwice">Whether this follows: <c>offset = 0;</c></param>
    /// <returns>Null if nothing is found.</returns>
    static string FindFieldName(Action<CodeBuilder, TestClassBuilder> writeType, bool usesLocalUnsafe = false, bool storesTwice = false)
    {
        var builder = new TestClassBuilder("Node");
        var constants = builder.Constants;
        var offset = constants.GetOrAddFieldref("Node", "offset", "J");
        builder.AddField(AccessFlag.Static, "UNSAFE", "Lsun/misc/Unsafe;");
        builder.AddField(AccessFlag.Static, "offset", "J");
        builder.AddMethod(AccessFlag.Static, "<clinit>", "()V", 3, 2, (code, _) =>
        {
            writeType(code, builder);
            code.Astore0();
            code.GetStatic(constants.GetOrAddFieldref("Node", "UNSAFE", "Lsun/misc/Unsafe;"));
            if (usesLocalUnsafe)
                code.Astore1().Aload1();

            code.Aload0().Ldc(constants.GetOrAddString("next"));
            code.InvokeVirtual(constants.GetOrAddMethodref("java/lang/Class", "getDeclaredField", "(Ljava/lang/String;)Ljava/lang/reflect/Field;"));
            code.InvokeVirtual(constants.GetOrAddMethodref("sun/misc/Unsafe", "objectFieldOffset", "(Ljava/lang/reflect/Field;)J"));
            code.PutStatic(offset);
            if (storesTwice)
                code.Lconst0().PutStatic(offset);

            code.Return();
        });

        var loaded = builder.Load(ClassFileParseOptions.Compiler2);
        var context = new RuntimeByteCodeJavaType.FinishContext(JVM.Context, null, loaded.ClassFile, (RuntimeByteCodeJavaType)loaded.Type, null);
        return UnsafeOffsets.FindFieldName(context, loaded.Type.GetFieldWrapper("offset", "J"));
    }

    /// <summary>
    /// <c>type = Node.class;</c>
    /// </summary>
    [TestMethod]
    public void ClassLiteral() => FindFieldName((code, builder) => code.Ldc(builder.Class("Node"))).Should().Be("next");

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
