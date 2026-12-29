using FluentAssertions;

using IKVM.ByteCode;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The tests of <see cref="CompilerLinkageTests"/> with the second compiler.
/// </summary>
[TestClass]
public class Compiler2LinkageTests : CompilerLinkageTests
{

    static UseCompiler2 compiler;

    /// <summary>
    /// Turns the second compiler on before the classes of the tests are loaded.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize2(TestContext context) => compiler = new UseCompiler2();

    /// <summary>
    /// Turns the second compiler off again, if it was off before.
    /// </summary>
    [ClassCleanup(ClassCleanupBehavior.EndOfClass)]
    public static void ClassCleanup2() => compiler.Dispose();

    /// <summary>
    /// Since Java 11, javac compiles the call of a private method inside of its interface to invokeinterface. The first compiler refuses that, as
    /// HotSpot 8 did. The latest one calls the method.
    /// </summary>
    [TestMethod]
    public void PrivateMethodOfInterfaceIsCalled()
    {
        const string Greeter = "LinkageGreeter";
        var loader = new ByteArrayClassLoader();
        var face = new TestClassBuilder(Greeter, AccessFlag.Public | AccessFlag.Interface | AccessFlag.Abstract, 52);
        face.AddMethod(AccessFlag.Private, "getText", "()Ljava/lang/String;", 1, 1, (code, handlers) => code.Ldc(face.Constants.GetOrAddString("hello")).Areturn());
        face.AddMethod(AccessFlag.Public, "greet", "()Ljava/lang/String;", 1, 1, (code, handlers) => code.Aload0().InvokeInterface(face.Constants.GetOrAddInterfaceMethodref(Greeter, "getText", "()Ljava/lang/String;"), 1, 0).Areturn());
        loader.Define(Greeter, face.ToArray());

        var c = new TestClassBuilder("LinkagePoliteGreeter", Greeter);
        c.AddDefaultConstructor();
        c.AddMethod("m", "()Ljava/lang/String;", 2, 0, (code, handlers) => code
            .New(c.Class(c.Name)).Dup().InvokeSpecial(c.Constants.GetOrAddMethodref(c.Name, "<init>", "()V"))
            .InvokeInterface(c.Constants.GetOrAddInterfaceMethodref(Greeter, "greet", "()Ljava/lang/String;"), 1, 0).Areturn());

        c.Load(loader).GetRuntimeType().GetMethod("m").Invoke(null, []).Should().Be("hello");
    }

}
