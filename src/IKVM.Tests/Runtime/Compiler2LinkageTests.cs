using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The tests of <see cref="CompilerLinkageTests"/> with the second compiler.
/// </summary>
[TestClass]
public class Compiler2LinkageTests : CompilerLinkageTests
{

    static UseCompiler2 compiler;

    [ClassInitialize]
    public static void ClassInitialize2(TestContext context) => compiler = new UseCompiler2();

    [ClassCleanup(ClassCleanupBehavior.EndOfClass)]
    public static void ClassCleanup2() => compiler.Dispose();

}
