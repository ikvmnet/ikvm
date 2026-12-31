using System.IO;
using System.Threading.Tasks;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Tools;

/// <summary>
/// Runs <c>wsimport</c>, which writes the Java classes for calling a web service from its description (WSDL).
/// </summary>
[TestClass]
public class WsimportTests
{

    /// <summary>
    /// The description of a web service with a single operation, <c>int add(int a, int b)</c>.
    /// </summary>
    const string CalculatorWsdl = """
        <definitions name="CalculatorService" targetNamespace="http://ikvm.org/calculator" xmlns:tns="http://ikvm.org/calculator" xmlns="http://schemas.xmlsoap.org/wsdl/" xmlns:soap="http://schemas.xmlsoap.org/wsdl/soap/">
          <types>
            <xs:schema targetNamespace="http://ikvm.org/calculator" xmlns:xs="http://www.w3.org/2001/XMLSchema">
              <xs:element name="add" type="tns:add"/>
              <xs:element name="addResponse" type="tns:addResponse"/>
              <xs:complexType name="add">
                <xs:sequence>
                  <xs:element name="a" type="xs:int"/>
                  <xs:element name="b" type="xs:int"/>
                </xs:sequence>
              </xs:complexType>
              <xs:complexType name="addResponse">
                <xs:sequence>
                  <xs:element name="return" type="xs:int"/>
                </xs:sequence>
              </xs:complexType>
            </xs:schema>
          </types>
          <message name="add">
            <part name="parameters" element="tns:add"/>
          </message>
          <message name="addResponse">
            <part name="parameters" element="tns:addResponse"/>
          </message>
          <portType name="Calculator">
            <operation name="add">
              <input message="tns:add"/>
              <output message="tns:addResponse"/>
            </operation>
          </portType>
          <binding name="CalculatorBinding" type="tns:Calculator">
            <soap:binding transport="http://schemas.xmlsoap.org/soap/http" style="document"/>
            <operation name="add">
              <input>
                <soap:body use="literal"/>
              </input>
              <output>
                <soap:body use="literal"/>
              </output>
            </operation>
          </binding>
          <service name="CalculatorService">
            <port name="CalculatorPort" binding="tns:CalculatorBinding">
              <soap:address location="http://localhost/calculator"/>
            </port>
          </service>
        </definitions>
        """;

    /// <summary>
    /// The version is that of JAX-WS in OpenJDK 8.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task CanDisplayVersion()
    {
        var r = await JdkTool.RunAsync("wsimport", "-version");
        r.ExitCode.Should().Be(0, "wsimport printed: {0}", r.StandardError);
        r.StandardOutput.Trim().Should().Be("wsimport version \"2.2.9\"");
    }

    /// <summary>
    /// The help starts with the arguments.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task CanDisplayHelp()
    {
        var r = await JdkTool.RunAsync("wsimport", "-help");
        r.ExitCode.Should().Be(0, "wsimport printed: {0}", r.StandardError);
        r.StandardOutput.Trim().Should().StartWith("Usage: wsimport [options] <WSDL_URI>");
    }

    /// <summary>
    /// The tool writes the interface of the service and compiles it, so its method can be looked up.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task CanImportWsdl()
    {
        var dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(dir);

        try
        {
            var wsdl = Path.Combine(dir, "CalculatorService.wsdl");
            File.WriteAllText(wsdl, CalculatorWsdl);

            var r = await JdkTool.RunAsync("wsimport", "-d", dir, wsdl);
            r.ExitCode.Should().Be(0, "wsimport printed: {0}{1}", r.StandardOutput, r.StandardError);

            var loader = new java.net.URLClassLoader([new java.io.File(dir).toURI().toURL()]);
            var add = loader.loadClass("org.ikvm.calculator.Calculator").getMethod("add", java.lang.Integer.TYPE, java.lang.Integer.TYPE);
            add.getReturnType().Should().BeSameAs(java.lang.Integer.TYPE);
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

}
