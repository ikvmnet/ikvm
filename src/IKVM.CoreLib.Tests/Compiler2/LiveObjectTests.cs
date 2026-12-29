using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;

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
