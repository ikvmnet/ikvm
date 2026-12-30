using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.CoreLib.Tests.CodeAnalysis;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Compiler2;

/// <summary>
/// Objects that Unsafe.defineAnonymousClass has put in the place of string constants. They can be of any class.
/// </summary>
[TestClass]
public class LiveObjectTests : CompilerTestBase
{

    /// <summary>
    /// Initializes a new instance, in which the object "TEXT" takes the place of the constant "text".
    /// </summary>
    public LiveObjectTests() => (ReplacedString, Version) = ("text", ClassFormatVersion.Java8);

    /// <summary>
    /// ldc loads the object. For a string there would be no nop: that prevents a tail call, and only the load of an object is one.
    /// </summary>
    [TestMethod]
    public void LoadedByLdc()
    {
        Compile("()Ljava/lang/Object;", code => code.Ldc(String("text")).Areturn()).Cil.Should().Equal("ldstr \"TEXT\"", "nop", "ret");
    }

    /// <summary>
    /// If the object is still needed after a branch, the stack map frame says that it is a String. The local variable has to be one for any object.
    /// </summary>
    [TestMethod]
    public void StringInStackMapFrame()
    {
        var method = Compile("(I)Ljava/lang/Object;", (code, tables) =>
        {
            var end = code.DefineLabel();

            code.Ldc(String("text")).Astore1();
            code.Iload0().Ifeq(end);
            code.InvokeStatic(Method("Lib", "work", "()V"));
            code.MarkLabel(end);
            tables.Frame([StackMapType.Int, "java/lang/String"]);
            code.Aload1().Areturn();
        });

        method.Locals.Should().Equal("Object");
        method.Cil.Should().Equal(
            "ldstr \"TEXT\"",
            "stloc 0",
            "ldarg 0",
            "brfalse L0",
            "call Lib.work",
            "L0:",
            "ldloc 0",
            "ret");
    }

    /// <summary>
    /// The same on the operand stack. The other path brings a real string, but the cast looks at both.
    /// </summary>
    [TestMethod]
    public void StringOnStackInStackMapFrame()
    {
        Compile("(I)Ljava/lang/String;", (code, tables) =>
        {
            var other = code.DefineLabel();
            var end = code.DefineLabel();

            code.Iload0().Ifeq(other);
            code.Ldc(String("text")).Goto(end);
            code.MarkLabel(other);
            tables.Frame([StackMapType.Int]);
            code.Ldc(String("other"));
            code.MarkLabel(end);
            tables.Frame([StackMapType.Int], "java/lang/String");
            code.Areturn();
        }).Cil.Should().Equal(
            "ldarg 0",
            "brfalse L0",
            "ldstr \"TEXT\"",
            "br L1",
            "L0:",
            "ldstr \"other\"",
            "L1:",
            "castclass String",
            "ret");
    }

    /// <summary>
    /// The JVM accepts the object wherever a String is expected. .NET would read any object as one, so a cast has to look at it.
    /// </summary>
    [TestMethod]
    public void UsedAsString()
    {
        Compile("()V", code => code
            .Ldc(String("text")).InvokeStatic(Method("Lib", "say", "(Ljava/lang/String;)V"))
            .Ldc(String("text")).InvokeVirtual(Method("java/lang/Object", "toString", "()Ljava/lang/String;")).Pop()
            .Return()).Cil.Should().StartWith([
            "ldstr \"TEXT\"",
            "castclass String",
            "call Lib.say",
            "ldstr \"TEXT\"",
            "callvirt Object.ToString"]);
    }

    /// <summary>
    /// What replaces the call of an intrinsic relies on the class of the arguments. So the method itself has to be called with the object.
    /// </summary>
    [TestMethod]
    public void ArgumentOfIntrinsic()
    {
        Compile("(LUnsafe;)I", code => code
            .Aload0().Ldc(String("text")).Ldc2W(Long(8)).InvokeVirtual(Method("Unsafe", "getInt", "(Ljava/lang/Object;J)I")).Ireturn()).Cil.Should().Contain("callvirt Unsafe.getInt");
    }

    /// <summary>
    /// A bootstrap method gets the object as an argument. A parameter for a string needs a cast, one for any object doesn't.
    /// </summary>
    [TestMethod]
    public void ArgumentOfBootstrapMethod()
    {
        var method = Compile("()V", code => code
            .InvokeDynamic(CallSite("run", "()V", StaticMethodHandle("Bootstrap", "many", "(Ljava/lang/invoke/MethodHandles$Lookup;Ljava/lang/String;Ljava/lang/invoke/MethodType;Ljava/lang/String;[Ljava/lang/Object;)Ljava/lang/invoke/CallSite;"), String("text"), String("text")), 0, 0)
            .Return());

        method.Stubs["bootstrap2"].SkipWhile(i => i != "ldstr \"TEXT\"").TakeWhile(i => i != "isinst CallSite").Should().Equal(
            "ldstr \"TEXT\"", "castclass String",
            "ldc.i4 1", "newarr Object",
            "dup", "ldc.i4 0", "ldstr \"TEXT\"", "stelem Object",
            "call Bootstrap.many");
    }

}
