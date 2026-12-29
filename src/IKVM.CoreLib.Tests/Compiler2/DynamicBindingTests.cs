using System;
using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Compiler2.JavaClasses;
using IKVM.CoreLib.Tests.Linking;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Fields and methods of classes that can't be loaded when the code is compiled.
/// </summary>
[TestClass]
public class DynamicBindingTests : CompilerTestBase
{

    /// <summary>
    /// Every access to a field is the call of a method that finds the field when it is called for the first time, and keeps a delegate for it.
    /// </summary>
    [TestMethod]
    public void Fields()
    {
        var method = Compile("(LLost;)V", code => code
            .Aload0().Aload0().GetField(Field("Lost", "count", "I")).PutField(Field("Lost", "count", "I"))
            .GetStatic(Field("Lost", "total", "I")).PutStatic(Field("Lost", "total", "I"))
            .Return());
        method.Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "brfalse L0",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicCast",
            "L0:",
            "stloc 0",
            "ldloc 0",
            "ldloc 0",
            "call stub2",
            "call stub4",
            "call stub6",
            "call stub8",
            "leave L1",
            "L1:",
            "ret");
        method.Stubs["stub2"].Should().Equal(
            "ldsfld target",
            "brtrue L0",
            "ldc.i4 1",
            "ldstr \"Lost\"",
            "ldstr \"count\"",
            "ldstr \"I\"",
            "call GetCallerID",
            "call DynamicBinderMemberLookup<Func<Object, Int32>>",
            "volatile",
            "stsfld target",
            "L0:",
            "ldsfld target",
            "ldarg 0",
            "callvirt Func<Object, Int32>.Invoke",
            "ret");
        method.Stubs["stub4"].Should().Equal(
            "ldsfld target3",
            "brtrue L0",
            "ldc.i4 3",
            "ldstr \"Lost\"",
            "ldstr \"count\"",
            "ldstr \"I\"",
            "call GetCallerID",
            "call DynamicBinderMemberLookup<Action<Object, Int32>>",
            "volatile",
            "stsfld target3",
            "L0:",
            "ldsfld target3",
            "ldarg 0",
            "ldarg 1",
            "callvirt Action<Object, Int32>.Invoke",
            "ret");
        method.Stubs["stub6"].Should().Equal(
            "ldsfld target5",
            "brtrue L0",
            "ldc.i4 2",
            "ldstr \"Lost\"",
            "ldstr \"total\"",
            "ldstr \"I\"",
            "call GetCallerID",
            "call DynamicBinderMemberLookup<Func<Int32>>",
            "volatile",
            "stsfld target5",
            "L0:",
            "ldsfld target5",
            "callvirt Func<Int32>.Invoke",
            "ret");
        method.Stubs["stub8"].Should().Equal(
            "ldsfld target7",
            "brtrue L0",
            "ldc.i4 4",
            "ldstr \"Lost\"",
            "ldstr \"total\"",
            "ldstr \"I\"",
            "call GetCallerID",
            "call DynamicBinderMemberLookup<Action<Int32>>",
            "volatile",
            "stsfld target7",
            "L0:",
            "ldsfld target7",
            "ldarg 0",
            "callvirt Action<Int32>.Invoke",
            "ret");
    }

    /// <summary>
    /// .NET can't call the method directly, although its class is there. So the call looks for it as if the class weren't.
    /// </summary>
    [TestMethod]
    public void MethodThatClrCannotCall()
    {
        Settings = new() { DynamicOnlyMethod = "close" };

        var method = Compile("(LSubject;)V", code => code.Aload0().InvokeVirtual(Method("Subject", "close", "()V")).Return());

        method.Cil.Should().Equal("ldarg 0", "call stub2", "leave L0", "L0:", "ret");
        method.Stubs["stub2"].Should().ContainInOrder("ldstr \"Subject\"", "ldstr \"close\"", "call DynamicBinderMemberLookup<Action<Subject>>", "callvirt Action<Subject>.Invoke");
    }

    /// <summary>
    /// The method has more parameters than a delegate can have. The last arguments are packed into one.
    /// </summary>
    [TestMethod]
    public void ManyArguments()
    {
        var method = Compile("(I)V", code =>
        {
            for (var i = 0; i < 9; i++)
                code.Iload0();

            code.InvokeStatic(Method("Lost", "run", "(IIIIIIIII)V")).Return();
        }, maxStack: 9);

        method.Stubs["stub2"].Skip(11).Should().Equal(
            "ldsfld target",
            "ldarg 0", "ldarg 1", "ldarg 2", "ldarg 3", "ldarg 4", "ldarg 5", "ldarg 6", "ldarg 7", "ldarg 8",
            "newobj ArgumentPack<Int32, Int32>",
            "callvirt Action<Int32, Int32, Int32, Int32, Int32, Int32, Int32, ArgumentPack<Int32, Int32>>.Invoke",
            "ret");
    }

    /// <summary>
    /// The same for the call of a method, with every instruction.
    /// </summary>
    [TestMethod]
    public void Methods()
    {
        var method = Compile("(LLost;)V", code =>
        {
            code.InvokeStatic(Method("Lost", "run", "()V"));
            code.Aload0().InvokeVirtual(Method("Lost", "close", "()V"));
            code.Aload0().Iconst1().InvokeInterface(InterfaceMethod("LostInterface", "use", "(I)V"), 2, 0);
            code.Return();
        });
        method.Cil.Should().Equal(
            "ldarg 0",
            "dup",
            "brfalse L0",
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicCast",
            "L0:",
            "stloc 0",
            "call stub2",
            "ldloc 0",
            "call stub4",
            "ldloc 0",
            "ldc.i4 1",
            "call stub6",
            "leave L1",
            "L1:",
            "ret");
        method.Stubs["stub2"].Should().Equal(
            "ldsfld target",
            "brtrue L0",
            "ldc.i4 6",
            "ldstr \"Lost\"",
            "ldstr \"run\"",
            "ldstr \"()V\"",
            "call GetCallerID",
            "call DynamicBinderMemberLookup<Action>",
            "volatile",
            "stsfld target",
            "L0:",
            "ldsfld target",
            "callvirt Action.Invoke",
            "ret");
        method.Stubs["stub4"].Should().Equal(
            "ldsfld target3",
            "brtrue L0",
            "ldc.i4 5",
            "ldstr \"Lost\"",
            "ldstr \"close\"",
            "ldstr \"()V\"",
            "call GetCallerID",
            "call DynamicBinderMemberLookup<Action<Object>>",
            "volatile",
            "stsfld target3",
            "L0:",
            "ldsfld target3",
            "ldarg 0",
            "callvirt Action<Object>.Invoke",
            "ret");
        method.Stubs["stub6"].Should().Equal(
            "ldsfld target5",
            "brtrue L0",
            "ldc.i4 9",
            "ldstr \"LostInterface\"",
            "ldstr \"use\"",
            "ldstr \"(I)V\"",
            "call GetCallerID",
            "call DynamicBinderMemberLookup<Action<Object, Int32>>",
            "volatile",
            "stsfld target5",
            "L0:",
            "ldsfld target5",
            "ldarg 0",
            "ldarg 1",
            "callvirt Action<Object, Int32>.Invoke",
            "ret");
    }

    /// <summary>
    /// Every interface has the methods of <c>java.lang.Object</c>, also one that can't be loaded.
    /// </summary>
    [TestMethod]
    public void MethodOfObjectForMissingInterface()
    {
        var method = Compile("(LLost;)Ljava/lang/String;", code => code.Aload0().InvokeInterface(Constants.GetOrAddInterfaceMethodref("Lost", "toString", "()Ljava/lang/String;"), 1, 0).Areturn());

        method.Warnings.Should().BeEmpty();
        method.Cil.Skip(method.Cil.Count - 3).Should().Equal("call stub2", "nop", "ret");
        method.Stubs["stub2"].Should().ContainInOrder("ldstr \"Lost\"", "ldstr \"toString\"", "call GetCallerID");
    }

    /// <summary>
    /// The method for a constructor returns the new object.
    /// </summary>
    [TestMethod]
    public void Constructor()
    {
        var method = Compile("()Ljava/lang/Object;", code => code.New(Class("Lost")).Dup().Iconst1().InvokeSpecial(Method("Lost", "<init>", "(I)V")).Areturn());
        method.Cil.Should().Equal(
            "ldstr \"Lost\"",
            "call GetDynamicClass",
            "call DynamicNewCheckOnly",
            "ldc.i4 1",
            "call stub2",
            "nop",
            "ret");
        method.Stubs["stub2"].Should().Equal(
            "ldsfld target",
            "brtrue L0",
            "ldc.i4 8",
            "ldstr \"Lost\"",
            "ldstr \"<init>\"",
            "ldstr \"(I)V\"",
            "call GetCallerID",
            "call DynamicBinderMemberLookup<Func<Int32, Object>>",
            "volatile",
            "stsfld target",
            "L0:",
            "ldsfld target",
            "ldarg 0",
            "callvirt Func<Int32, Object>.Invoke",
            "ret");
    }

    /// <summary>
    /// All instructions of a class that do the same with a field share one method.
    /// </summary>
    [TestMethod]
    public void FieldIsBoundOnce()
    {
        var methods = CompileAll(
            new(AccessFlag.Static, "first", "()I", (code, _) => code.GetStatic(Field("Lost", "total", "I")).GetStatic(Field("Lost", "total", "I")).Iadd().Ireturn()),
            new(AccessFlag.Static, "second", "()I", (code, _) => code.GetStatic(Field("Lost", "total", "I")).Ireturn()));

        methods[1].Stubs.Should().ContainSingle();
        methods[0].Cil.Should().Equal("call stub2", "call stub2", "add", "ret");
        methods[1].Cil.Should().StartWith("call stub2");
    }

    /// <summary>
    /// The bootstrap method of a call site shares its method with an instruction that calls it.
    /// </summary>
    [TestMethod]
    public void BootstrapMethodIsBoundOnce()
    {
        const string Descriptor = "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;)Ljava/lang/invoke/CallSite;";

        Version = ClassFormatVersion.Java8;
        var method = Compile("()V", code => code
            .AconstNull().AconstNull().AconstNull().InvokeStatic(Method("Lost", "link", Descriptor)).Pop()
            .InvokeDynamic(CallSite("run", "()V", StaticMethodHandle("Lost", "link", Descriptor)), 0, 0).Return());

        method.Cil.Should().Contain("call stub2");
        method.Stubs.Keys.Where(i => i.StartsWith("stub")).Should().Equal("stub2");
    }

    /// <summary>
    /// A class from <c>Unsafe.defineAnonymousClass</c> can use the private methods of its host class, but only the runtime can call them.
    /// </summary>
    [TestMethod]
    public void PrivateMethodOfHostClass()
    {
        ClassName = "Box";
        Settings = new() { HostClass = TypeSystem.LoadType(TestTypes.Object, "Subject", LoadMode.Link) };
        var method = Compile("(LSubject;)V", code => code.Aload0().InvokeSpecial(Method("Subject", "hide", "()V")).Return());
        method.Cil.Should().Equal(
            "ldarg 0",
            "call stub2",
            "leave L0",
            "L0:",
            "ret");
        method.Stubs["stub2"].Should().Equal(
            "ldsfld target",
            "brtrue L0",
            "ldc.i4 7",
            "ldstr \"Subject\"",
            "ldstr \"hide\"",
            "ldstr \"()V\"",
            "call GetHostCallerID",
            "call DynamicBinderMemberLookup<Action<Subject>>",
            "volatile",
            "stsfld target",
            "L0:",
            "ldsfld target",
            "ldarg 0",
            "callvirt Action<Subject>.Invoke",
            "ret");
    }

    /// <summary>
    /// The same holds for the private fields of the host class.
    /// </summary>
    [TestMethod]
    public void PrivateFieldOfHostClass()
    {
        ClassName = "Box";
        Settings = new() { HostClass = TypeSystem.LoadType(TestTypes.Object, "Subject", LoadMode.Link) };
        var method = Compile("(LSubject;)I", code => code.Aload0().GetField(Field("Subject", "hidden", "I")).Ireturn());
        method.Warnings.Should().BeEmpty();
        method.Cil.Should().Equal(
            "ldarg 0",
            "call stub2",
            "nop",
            "ret");
        method.Stubs["stub2"].Should().ContainInOrder(
            "ldc.i4 1",
            "ldstr \"Subject\"",
            "ldstr \"hidden\"",
            "ldstr \"I\"",
            "call GetHostCallerID",
            "call DynamicBinderMemberLookup<Func<Subject, Int32>>");

        Compile("(LSubject;I)V", code => code.Aload0().Iload1().PutField(Field("Subject", "hidden", "I")).Return()).Cil.Should().Contain("call stub2");
    }

    /// <summary>
    /// What the runtime does for a missing class is a call. If the method returns the result, something has to stand between the call and ret.
    /// </summary>
    [TestMethod]
    public void ResultForClassThatCannotBeLoaded()
    {
        foreach (var writeCode in new Action<CodeBuilder>[]
        {
            code => code.Iload0().Anewarray(Class("Lost")).Areturn(),
            code => code.Aload1().Checkcast(Class("Lost")).Areturn(),
            code => code.Aload1().Checkcast(Class("[LLost;")).Iload0().Aaload().Areturn(),
            code => code.Ldc(Class("Lost")).Areturn(),
            code => code.Iload0().Iload0().Multianewarray(Class("[[LLost;"), 2).Areturn(),
            code => code.New(Class("Lost")).Dup().InvokeSpecial(Method("Lost", "<init>", "()V")).Areturn(),
        })
        {
            var cil = Compile("(ILjava/lang/Object;)Ljava/lang/Object;", writeCode).Cil;
            cil.Take(cil.Count - 2).Last(i => !i.EndsWith(":")).Should().StartWith("call ");
            cil.Skip(cil.Count - 2).Should().Equal("nop", "ret");
        }
    }

}
