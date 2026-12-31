using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Tools;

/// <summary>
/// Runs <c>wsgen</c>, which writes the description (WSDL) of a web service and the classes of its messages.
/// </summary>
[TestClass]
public class WsgenTests
{

    /// <summary>
    /// A web service with a single operation.
    /// </summary>
    const string CalculatorSource = """
        package ikvm.tests.wsgen;

        import javax.jws.*;

        @WebService(serviceName = "CalculatorService")
        public class Calculator {

            public int add(@WebParam(name = "a") int a, @WebParam(name = "b") int b) {
                return a + b;
            }

        }
        """;

    /// <summary>
    /// The version is that of JAX-WS in OpenJDK 8.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task CanDisplayVersion()
    {
        var r = await JdkTool.RunAsync("wsgen", "-version");
        r.ExitCode.Should().Be(0, "wsgen printed: {0}", r.StandardError);
        r.StandardOutput.Trim().Should().Be("wsgen version \"2.2.9\"");
    }

    /// <summary>
    /// The help starts with the arguments.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task CanDisplayHelp()
    {
        var r = await JdkTool.RunAsync("wsgen", "-help");
        r.ExitCode.Should().Be(0, "wsgen printed: {0}", r.StandardError);
        r.StandardOutput.Trim().Should().StartWith("Usage: WSGEN [options] <SEI>");
    }

    /// <summary>
    /// <c>-Xendorsed</c> makes the tool load the web service API from the JAR files of the JDK, which IKVM doesn't have.
    /// It was needed on Java 6 and has no effect today, but scripts can still contain it.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task CanUseEndorsedOption()
    {
        var r = await JdkTool.RunAsync("wsgen", "-Xendorsed", "-version");
        r.ExitCode.Should().Be(0, "wsgen printed: {0}", r.StandardError);
        r.StandardOutput.Trim().Should().Be("wsgen version \"2.2.9\"");
    }

    /// <summary>
    /// The description has the operation of the service, and there is a class for each of its two messages.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task CanGenerateWsdl()
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit("ikvm.tests.wsgen.Calculator", CalculatorSource)]);
        compiler.Compile();

        var dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(dir);

        try
        {
            var jar = Path.Combine(dir, "calculator.jar");
            compiler.WriteJar(jar);

            var r = await JdkTool.RunAsync("wsgen", "-cp", jar, "-wsdl", "-d", dir, "-r", dir, "ikvm.tests.wsgen.Calculator");
            r.ExitCode.Should().Be(0, "wsgen printed: {0}{1}", r.StandardOutput, r.StandardError);

            XNamespace wsdl = "http://schemas.xmlsoap.org/wsdl/";
            var description = XDocument.Load(Path.Combine(dir, "CalculatorService.wsdl"));
            description.Root.Elements(wsdl + "portType").Elements(wsdl + "operation").Attributes("name").Select(i => i.Value).Should().Equal("add");

            var messages = Path.Combine(dir, "ikvm", "tests", "wsgen", "jaxws");
            Directory.GetFiles(messages).Select(Path.GetFileName).Should().BeEquivalentTo("Add.class", "AddResponse.class");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

}
