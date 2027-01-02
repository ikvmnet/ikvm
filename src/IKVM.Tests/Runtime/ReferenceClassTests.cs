using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Buffers;
using IKVM.ByteCode.Encoding;
using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using ClassFormatError = java.lang.ClassFormatError;
using JavaClass = java.lang.Class;
using NoClassDefFoundError = java.lang.NoClassDefFoundError;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests for classes that ikvmstub or the runtime generate from a .NET type. They have the annotation
/// <c>ikvm.lang.ReferenceClass</c>, or the attribute IKVM.NET.Assembly if an older version of ikvmstub made them.
/// </summary>
[TestClass]
public class ReferenceClassTests
{

    /// <summary>
    /// Compiles a class with an annotation.
    /// </summary>
    /// <param name="name">The name of the class.</param>
    /// <param name="annotation">The annotation as it stands in the source.</param>
    /// <returns></returns>
    static byte[] Compile(string name, string annotation)
    {
        var dot = name.LastIndexOf('.');
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(name, $"package {name.Substring(0, dot)}; {annotation} public class {name.Substring(dot + 1)} {{ }}")]);
        compiler.Compile();

        return compiler.GetClassBytes(name);
    }

    /// <summary>
    /// A class that is only there to compile against has no code. The error names the type that it was generated from.
    /// </summary>
    [TestMethod]
    public void ShouldNotBeLoaded()
    {
        var bytes = Compile("example.Described", "@ikvm.lang.ReferenceClass(\"Example.Described, Example\")");
        FluentActions.Invoking(() => new ByteArrayClassLoader().Define("example.Described", bytes))
            .Should().Throw<NoClassDefFoundError>().Which.getMessage().Should().Be("example.Described (reference class of Example.Described, Example)");
    }

    /// <summary>
    /// Stubs that people already have carry the attribute. Who defines one gets the class of the assembly.
    /// </summary>
    [TestMethod]
    public void ShouldUnderstandAttributeOfOlderStubs()
    {
        var builder = new ClassFileBuilder(new ClassFormatVersion(52, 0), AccessFlag.Public | AccessFlag.Super, "javax/xml/ws/soap/AddressingFeature", "java/lang/Object");
        var data = new BlobBuilder();
        new ClassFormatWriter(data.ReserveBytes(ClassFormatWriter.U2).GetBytes()).WriteU2(builder.Constants.GetOrAddUtf8(typeof(global::java.lang.Object).Assembly.FullName).Slot);
        builder.Attributes.Encoder.Attribute(builder.Constants.GetOrAddUtf8("IKVM.NET.Assembly"), data);
        var buffer = new BlobBuilder();
        builder.Serialize(buffer);

        new ByteArrayClassLoader().Define("javax.xml.ws.soap.AddressingFeature", buffer.ToArray()).Should().BeSameAs((JavaClass)typeof(global::javax.xml.ws.soap.AddressingFeature));
    }

    /// <summary>
    /// The runtime makes a class file of its own if a program asks for that of a compiled class. Programs that change class
    /// files read them that way, and what they define has to be the compiled class again.
    /// </summary>
    [TestMethod]
    public void ShouldReturnCompiledClassForItsClassFile()
    {
        var expected = (JavaClass)typeof(global::javax.xml.ws.soap.AddressingFeature);
        using var stream = expected.getResourceAsStream("AddressingFeature.class");
        var buffer = new global::java.io.ByteArrayOutputStream();
        for (int b; (b = stream.read()) >= 0;)
            buffer.write(b);

        new ByteArrayClassLoader().Define("javax.xml.ws.soap.AddressingFeature", buffer.toByteArray()).Should().BeSameAs(expected);
    }

    /// <summary>
    /// An anonymous class is always a new one, so it can't be that of an assembly.
    /// </summary>
    /// <param name="annotation"></param>
    [TestMethod]
    [DataRow("@ikvm.lang.ReferenceClass(\"javax.xml.ws.soap.AddressingFeature, IKVM.Java\")")]
    [DataRow("@ikvm.lang.ClassForwardedTo(\"javax.xml.ws.soap.AddressingFeature, IKVM.Java\")")]
    public void ShouldNotBecomeAnonymousClass(string annotation)
    {
        var field = ((JavaClass)typeof(global::sun.misc.Unsafe)).getDeclaredField("theUnsafe");
        field.setAccessible(true);
        var u = (global::sun.misc.Unsafe)field.get(null);

        var bytes = Compile("javax.xml.ws.soap.AddressingFeature", annotation);
        FluentActions.Invoking(() => u.defineAnonymousClass((JavaClass)typeof(global::java.lang.Object), bytes, null)).Should().Throw<ClassFormatError>();
    }

}
