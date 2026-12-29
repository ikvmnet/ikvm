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

    /// <summary>
    /// Turns the second compiler on before the classes of the tests are loaded.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize2(TestContext context)
    {
        compiler = new UseCompiler2();
        ClassInitialize(context);
    }

    /// <summary>
    /// Turns the second compiler off again, if it was off before.
    /// </summary>
    [ClassCleanup(ClassCleanupBehavior.EndOfClass)]
    public static void ClassCleanup2() => compiler.Dispose();

}
