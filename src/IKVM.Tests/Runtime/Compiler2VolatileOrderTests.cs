using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// The tests of <see cref="VolatileOrderTests"/> with the second compiler.
/// </summary>
[TestClass]
public class Compiler2VolatileOrderTests : VolatileOrderTests
{

    static UseCompiler2 compiler;

    /// <summary>
    /// Turns the second compiler on before the class of the tests is loaded.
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
