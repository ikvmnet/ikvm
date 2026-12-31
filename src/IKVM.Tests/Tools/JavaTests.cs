using System.IO;
using System.Threading.Tasks;

using com.sun.tools.javac.main;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Tools;

/// <summary>
/// Runs <c>java</c>, which starts a Java program.
/// </summary>
[TestClass]
public class JavaTests
{

    /// <summary>
    /// The class path has the <c>tools.jar</c> of the image, as Ant and Maven have it. Its classes stand for those of an
    /// assembly that <c>java</c> itself does not refer to.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task CanRunCompilerFromToolsJar()
    {
        var jar = Path.Combine(java.lang.System.getProperty("java.home"), "lib", "tools.jar");
        var r = await JdkTool.RunAsync("java", "-cp", jar, "com.sun.tools.javac.Main", "-version");
        r.ExitCode.Should().Be(0, "java printed: {0}{1}", r.StandardOutput, r.StandardError);
        r.StandardError.Trim().Should().Be("javac " + JavaCompiler.version());
    }

}
