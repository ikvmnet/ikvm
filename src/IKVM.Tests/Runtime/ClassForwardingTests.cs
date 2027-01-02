using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using JavaClass = java.lang.Class;
using NoClassDefFoundError = java.lang.NoClassDefFoundError;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests for classes with the annotation <c>ikvm.lang.ClassForwardedTo</c>. Who defines such a class gets the .NET type that
/// it names.
/// </summary>
[TestClass]
public class ClassForwardingTests
{

    /// <summary>
    /// Compiles a class that is forwarded to a type.
    /// </summary>
    /// <param name="name">The name of the class.</param>
    /// <param name="type">The assembly qualified name of the type.</param>
    /// <returns></returns>
    static byte[] Compile(string name, string type)
    {
        var dot = name.LastIndexOf('.');
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(name, $$"""
            package {{name.Substring(0, dot)}};

            @ikvm.lang.ClassForwardedTo("{{type}}")
            public class {{name.Substring(dot + 1)}} { }
            """)]);
        compiler.Compile();

        return compiler.GetClassBytes(name);
    }

    /// <summary>
    /// The type can be written in .NET or compiled from Java, and be nested in another one. The interface of a delegate has no
    /// type of its own, so it names the delegate.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="type"></param>
    [TestMethod]
    [DataRow("cli.IKVM.Tests.Runtime.ClassForwardingTarget", "IKVM.Tests.Runtime.ClassForwardingTarget, IKVM.Tests")]
    [DataRow("cli.IKVM.Tests.Runtime.ClassForwardingTarget$Nested", "IKVM.Tests.Runtime.ClassForwardingTarget+Nested, IKVM.Tests")]
    [DataRow("cli.System.Action$Method", "System.Action, mscorlib")]
    [DataRow("javax.xml.ws.soap.Addressing", "javax.xml.ws.soap.Addressing, IKVM.Java")]
    [DataRow("javax.xml.ws.soap.AddressingFeature$Responses", "javax.xml.ws.soap.AddressingFeature+Responses, IKVM.Java")]
    public void ShouldReturnType(string name, string type)
    {
        var expected = JavaClass.forName(name, false, ((JavaClass)System.Type.GetType(type, true)).getClassLoader());
        new ByteArrayClassLoader().Define(name, Compile(name, type)).Should().BeSameAs(expected);
    }

    /// <summary>
    /// A class file can't stand for a class with another name.
    /// </summary>
    [TestMethod]
    public void ShouldRefuseTypeWithOtherName()
    {
        var bytes = Compile("example.Other", "IKVM.Tests.Runtime.ClassForwardingTarget, IKVM.Tests");
        FluentActions.Invoking(() => new ByteArrayClassLoader().Define("example.Other", bytes))
            .Should().Throw<NoClassDefFoundError>().Which.getMessage().Should().Contain("example.Other").And.Contain("IKVM.Tests.Runtime.ClassForwardingTarget");
    }

    /// <summary>
    /// The error names the class, and says what .NET did not find.
    /// </summary>
    /// <param name="type"></param>
    /// <param name="missing"></param>
    [TestMethod]
    [DataRow("Example.Missing, IKVM.Tests", "Example.Missing")]
    [DataRow("Example.Missing, NoSuchAssembly", "NoSuchAssembly")]
    public void ShouldReportMissingType(string type, string missing)
    {
        var bytes = Compile("cli.Example.Missing", type);
        FluentActions.Invoking(() => new ByteArrayClassLoader().Define("cli.Example.Missing", bytes))
            .Should().Throw<NoClassDefFoundError>().Which.getMessage().Should().Contain("cli.Example.Missing").And.Contain(missing);
    }

    /// <summary>
    /// A class that is loaded from the same place as the forwarded one can use the type.
    /// </summary>
    [TestMethod]
    public void ShouldLinkOtherClassesToType()
    {
        var compiler = new InMemoryCompiler([
            new InMemoryCodeUnit("cli.IKVM.Tests.Runtime.ClassForwardingTarget", """
                package cli.IKVM.Tests.Runtime;

                @ikvm.lang.ClassForwardedTo("IKVM.Tests.Runtime.ClassForwardingTarget, IKVM.Tests")
                public class ClassForwardingTarget {

                    public static native String Greet();

                }
                """),
            new InMemoryCodeUnit("example.User", """
                package example;

                public class User {

                    public static String call() {
                        return cli.IKVM.Tests.Runtime.ClassForwardingTarget.Greet();
                    }

                }
                """),
        ]);
        compiler.Compile();

        compiler.GetClass("example.User").getMethod("call").invoke(null).Should().Be("hello from .NET");
    }

}
