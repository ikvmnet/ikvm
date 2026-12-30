using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Calls of intrinsic methods, which are replaced by other code.
/// </summary>
[TestClass]
public class IntrinsicTests : CompilerTestBase
{

    /// <summary>
    /// What replaces a call can depend on whether it is executed several times.
    /// </summary>
    [TestMethod]
    public void CallThatIsExecutedOnce()
    {
        Compile("(LUnsafe;Ljava/lang/Object;I)V", code =>
        {
            var a = code.DefineLabel();

            code.Aload0().Aload1().Ldc2W(Long(8)).InvokeVirtual(Method("Unsafe", "getInt", "(Ljava/lang/Object;J)I")).Pop();
            code.MarkLabel(a);
            code.Aload0().Aload1().Ldc2W(Long(8)).InvokeVirtual(Method("Unsafe", "getInt", "(Ljava/lang/Object;J)I")).Pop();
            code.Iload2().Ifne(a);
            code.Aload0().Aload1().Ldc2W(Long(8)).InvokeVirtual(Method("Unsafe", "getInt", "(Ljava/lang/Object;J)I")).Pop();
            code.Return();
        }).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldc.i8 8",
            "call getIntOnce",
            "pop",
            "L0:",
            "ldarg 0",
            "ldarg 1",
            "ldc.i8 8",
            "call getIntAtKnownOffset",
            "pop",
            "ldarg 2",
            "brtrue L0",
            "ldarg 0",
            "ldarg 1",
            "ldc.i8 8",
            "call getIntAtKnownOffset",
            "pop",
            "leave L1",
            "L1:",
            "ret");
    }

    /// <summary>
    /// The components of an Object array can be of any class.
    /// </summary>
    [TestMethod]
    public void ComponentOfObjectArrayNeedsCast()
    {
        Compile("(LUnsafe;[Ljava/lang/Object;J)LBox;", code => code
            .Aload0().Aload1().Lload2().InvokeVirtual(Method("Unsafe", "getObject", "(Ljava/lang/Object;J)Ljava/lang/Object;")).Checkcast(Class("Box")).Areturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldarg 2",
            "callvirt Unsafe.getObject",
            "castclass Box",
            "ret");
    }

    /// <summary>
    /// If a class can't be loaded, nobody knows whether the array is one of boxes. So neither the call is replaced nor the cast left out.
    /// </summary>
    [TestMethod]
    public void ArrayOfUncertainClass()
    {
        Version = ClassFormatVersion.Java8;
        Compile("(LUnsafe;[LBox;[LLost;I)LBox;", (code, tables) =>
        {
            var end = code.DefineLabel();

            code.Iload3().Ifeq(end);
            code.Aload2().Astore1();
            code.MarkLabel(end);
            tables.Frame(["Unsafe", "[LBox;", "[LLost;", StackMapType.Int]);
            code.Aload0().Aload1().Ldc2W(Long(8)).InvokeVirtual(Method("Unsafe", "getObject", "(Ljava/lang/Object;J)Ljava/lang/Object;")).Checkcast(Class("Box")).Areturn();
        }).Cil.Should().ContainInConsecutiveOrder(
            "callvirt Unsafe.getObject",
            "castclass Box",
            "ret");
    }

    /// <summary>
    /// The same holds for the object that the method is called on, which is the first argument for the code that replaces the call.
    /// </summary>
    [TestMethod]
    public void ObjectOfUncertainClass()
    {
        Version = ClassFormatVersion.Java8;
        Compile("(LUnsafe;LLost;I)I", (code, tables) =>
        {
            var end = code.DefineLabel();

            code.Iload2().Ifeq(end);
            code.Aload1().Astore0();
            code.MarkLabel(end);
            tables.Frame(["Unsafe", "Lost", StackMapType.Int]);
            code.Aload0().Aload1().Ldc2W(Long(8)).InvokeVirtual(Method("Unsafe", "getInt", "(Ljava/lang/Object;J)I")).Ireturn();
        }).Cil.Should().Contain("callvirt Unsafe.getInt");
    }

    /// <summary>
    /// A cast that can also be reached without the call is still necessary.
    /// </summary>
    [TestMethod]
    public void CastAtMergePointStays()
    {
        Compile("(LUnsafe;[LBox;JLjava/lang/Object;)LBox;", code =>
        {
            var a = code.DefineLabel();
            var b = code.DefineLabel();

            code.Aload(4).IfNull(a);
            code.Aload(4).Goto(b);
            code.MarkLabel(a);
            code.Aload0().Aload1().Lload2().InvokeVirtual(Method("Unsafe", "getObject", "(Ljava/lang/Object;J)Ljava/lang/Object;"));
            code.MarkLabel(b);
            code.Checkcast(Class("Box")).Areturn();
        }).Cil.Should().Equal(
            "ldarg 3",
            "brfalse L0",
            "ldarg 3",
            "br L1",
            "L0:",
            "ldarg 0",
            "ldarg 1",
            "ldarg 2",
            "callvirt Unsafe.getObject",
            "L1:",
            "castclass Box",
            "ret");
    }

    /// <summary>
    /// <c>x.getClass() == Box.class</c> compares two objects of System.Type, unless different classes can have the same one.
    /// </summary>
    [TestMethod]
    public void GetClassIsClassLiteral()
    {
        Compile("(Ljava/lang/Object;)I", code =>
        {
            var no = code.DefineLabel();

            code.Aload0().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;")).Ldc(Class("Box")).IfAcmpne(no);
            code.Iconst1().Ireturn();
            code.MarkLabel(no);
            code.Iconst2().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "callvirt Object.GetType",
            "ldtoken Box",
            "call Type.GetTypeFromHandle",
            "ceq",
            "brfalse L0",
            "ldc.i4 1",
            "ret",
            "L0:",
            "ldc.i4 2",
            "ret");
    }

    /// <summary>
    /// A cast names a class as well as a class literal does, but that isn't the one that x.getClass() is compared with.
    /// </summary>
    [TestMethod]
    public void GetClassIsCast()
    {
        Compile("(Ljava/lang/Object;Ljava/lang/Object;)I", code =>
        {
            var no = code.DefineLabel();

            code.Aload1().Aload0().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;")).Checkcast(Class("Box")).IfAcmpne(no);
            code.Iconst1().Ireturn();
            code.MarkLabel(no);
            code.Iconst2().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 1",
            "ldarg 0",
            "call getClass",
            "castclass Box",
            "ceq",
            "brfalse L0",
            "ldc.i4 1",
            "ret",
            "L0:",
            "ldc.i4 2",
            "ret");
    }

    /// <summary>
    /// <c>x.getClass() == y.getClass()</c> compares two objects of System.Type if one of the classes always has its own.
    /// </summary>
    [TestMethod]
    public void GetClassOfTwoObjects()
    {
        Compile("(LBox;Ljava/lang/Object;)I", code =>
        {
            var yes = code.DefineLabel();

            code.Aload0().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;")).Aload1().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;")).IfAcmpeq(yes);
            code.Aload1().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;")).Aload0().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;")).IfAcmpeq(yes);
            code.Aload1().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;")).Aload1().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;")).IfAcmpeq(yes);
            code.Iconst2().Ireturn();
            code.MarkLabel(yes);
            code.Iconst1().Ireturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "callvirt Object.GetType",
            "ldarg 1",
            "callvirt Object.GetType",
            "beq L0",
            "ldarg 1",
            "callvirt Object.GetType",
            "ldarg 0",
            "callvirt Object.GetType",
            "beq L0",
            "ldarg 1",
            "call getClass",
            "ldarg 1",
            "call getClass",
            "beq L0",
            "ldc.i4 2",
            "ret",
            "L0:",
            "ldc.i4 1",
            "ret");
    }

    /// <summary>
    /// Java compilers write <c>x.getClass()</c> to throw an exception if x is null.
    /// </summary>
    [TestMethod]
    public void GetClassAsNullCheck()
    {
        Compile("(Ljava/lang/Object;)V", code => code.Aload0().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;")).Pop().Return()).Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "ldvirtftn Object.ToString",
            "pop",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// The object of a call that isn't written is still converted.
    /// </summary>
    [TestMethod]
    public void GetClassOfValueType()
    {
        Compile("(LPoint;)V", code => code.Aload0().InvokeVirtual(Method("Point", "getClass", "()Ljava/lang/Class;")).Pop().Return()).Cil.Should().Equal(
            "ldarg 0",
            "box Point",
            "stloc 0",
            "ldloc 0",
            "dup",
            "ldvirtftn Object.ToString",
            "pop",
            "pop",
            "leave L0",
            "L0:",
            "ret");
    }

    /// <summary>
    /// If the second object is null, the stack trace has to contain the second line.
    /// </summary>
    [TestMethod]
    public void GetClassInDifferentLines()
    {
        Settings = new() { EmitsSymbols = true };
        Compile("(Ljava/lang/Object;LShape;)I", (code, method) =>
        {
            var x = code.DefineLabel();

            method.Line(1);
            code.Aload0().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;"));
            method.Line(2);
            code.Aload1().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;")).IfAcmpne(x);
            code.Iconst1().Ireturn();
            code.MarkLabel(x);
            code.Iconst0().Ireturn();
        }).Cil.Should().Equal(
            "// line 1",
            "ldarg 0",
            "call getClass",
            "// line 2",
            "ldarg 1",
            "call getClass",
            "ceq",
            "brfalse L0",
            "ldc.i4 1",
            "ret",
            "L0:",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// Some calls can only be replaced if an argument is a constant.
    /// </summary>
    [TestMethod]
    public void CallWithConstant()
    {
        Compile("(LUnsafe;Ljava/lang/Object;J)I", code => code
            .Aload0().Aload1().Lload2().InvokeVirtual(Method("Unsafe", "getInt", "(Ljava/lang/Object;J)I"))
            .Aload0().Aload1().Ldc2W(Long(16)).InvokeVirtual(Method("Unsafe", "getInt", "(Ljava/lang/Object;J)I"))
            .Iadd().Ireturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldarg 2",
            "callvirt Unsafe.getInt",
            "ldarg 0",
            "ldarg 1",
            "ldc.i8 16",
            "call getIntOnce",
            "add",
            "ret");
    }

    /// <summary>
    /// What comes from a Box array is certain to be a Box, so the cast isn't written.
    /// </summary>
    [TestMethod]
    public void ComponentOfBoxArrayNeedsNoCast()
    {
        Compile("(LUnsafe;[LBox;)LBox;", code => code
            .Aload0().Aload1().Ldc2W(Long(1)).InvokeVirtual(Method("Unsafe", "getObject", "(Ljava/lang/Object;J)Ljava/lang/Object;")).Checkcast(Class("Box"))
            .Areturn()).Cil.Should().Equal(
            "ldarg 0",
            "ldarg 1",
            "ldc.i8 1",
            "call getObjectAtKnownOffset",
            "ret");
    }

    /// <summary>
    /// The caller has made sure that the first object is a Shape. A stack map frame only says so, and then the object could be an array.
    /// </summary>
    [TestMethod]
    public void GetClassOfUncertainObject()
    {
        Version = ClassFormatVersion.Java8;
        Compile("(LShape;Ljava/lang/Object;)I", (code, tables) => WriteComparison(code, tables)).Cil.Should().Equal(
            "ldarg 0",
            "callvirt Object.GetType",
            "ldarg 1",
            "callvirt Object.GetType",
            "ceq",
            "brfalse L0",
            "ldc.i4 1",
            "ret",
            "L0:",
            "ldc.i4 0",
            "ret");
        Compile("(Ljava/lang/Object;Ljava/lang/Object;)I", (code, tables) =>
        {
            var next = code.DefineLabel();

            code.Goto(next);
            code.MarkLabel(next);
            tables.Frame(["Shape", "java/lang/Object"]);
            WriteComparison(code, tables);
        }).Cil.Should().Equal(
            "ldarg 0",
            "call getClass",
            "ldarg 1",
            "call getClass",
            "ceq",
            "brfalse L0",
            "ldc.i4 1",
            "ret",
            "L0:",
            "ldc.i4 0",
            "ret");
    }

    /// <summary>
    /// Writes a comparison of the classes of a Shape and another object.
    /// </summary>
    /// <param name="code"></param>
    /// <param name="tables"></param>
    void WriteComparison(CodeBuilder code, MethodTables tables)
    {
        var other = code.DefineLabel();

        code.Aload0().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;"));
        code.Aload1().InvokeVirtual(Method("java/lang/Object", "getClass", "()Ljava/lang/Class;"));
        code.IfAcmpne(other);
        code.Iconst1().Ireturn();

        tables.Frame(["Shape", "java/lang/Object"]);
        code.MarkLabel(other).Iconst0().Ireturn();
    }

}
