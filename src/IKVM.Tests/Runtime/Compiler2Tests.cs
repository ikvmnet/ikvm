using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The tests of <see cref="CompilerTests"/> with the second compiler. The results have to be the same, but it writes
/// other IL.
/// </summary>
[TestClass]
public class Compiler2Tests : CompilerTests
{

    static UseCompiler2 compiler;

    [ClassInitialize]
    public static void ClassInitialize2(TestContext context)
    {
        compiler = new UseCompiler2();
        ClassInitialize(context);
    }

    [ClassCleanup(ClassCleanupBehavior.EndOfClass)]
    public static void ClassCleanup2() => compiler.Dispose();

}
