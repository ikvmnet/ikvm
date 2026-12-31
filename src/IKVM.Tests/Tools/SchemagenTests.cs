using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml.Linq;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Tools;

/// <summary>
/// Runs <c>schemagen</c>, which writes an XML schema for Java classes.
/// </summary>
[TestClass]
public class SchemagenTests
{

    /// <summary>
    /// A class whose annotations decide what its schema looks like.
    /// </summary>
    const string OrderSource = """
        package ikvm.tests.schemagen;

        import javax.xml.bind.annotation.*;

        @XmlRootElement
        public class Order {

            @XmlAttribute
            public int id;

            public String customer;

        }
        """;

    /// <summary>
    /// The annotated field becomes an attribute, the other one an element.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task CanGenerateSchema()
    {
        var dir = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        Directory.CreateDirectory(dir);

        try
        {
            var source = Path.Combine(dir, "Order.java");
            File.WriteAllText(source, OrderSource);

            var r = await JdkTool.RunAsync("schemagen", "-d", dir, source);
            r.ExitCode.Should().Be(0, "schemagen printed: {0}{1}", r.StandardOutput, r.StandardError);

            XNamespace xs = "http://www.w3.org/2001/XMLSchema";
            var order = XDocument.Load(Path.Combine(dir, "schema1.xsd")).Root.Elements(xs + "complexType").Single();
            order.Descendants(xs + "attribute").Attributes("name").Select(i => i.Value).Should().Equal("id");
            order.Descendants(xs + "element").Attributes("name").Select(i => i.Value).Should().Equal("customer");
        }
        finally
        {
            Directory.Delete(dir, true);
        }
    }

}
