using System.IO;
using System.Linq;

using FluentAssertions;

using IKVM.Attributes;
using IKVM.CoreLib.Linking;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using ClassFile = IKVM.CoreLib.Linking.ClassFile<IKVM.Runtime.RuntimeJvmTypeSystem, IKVM.Runtime.RuntimeJavaType, IKVM.Runtime.RuntimeJavaMember, IKVM.Runtime.RuntimeJavaField, IKVM.Runtime.RuntimeJavaMethod>;

namespace IKVM.Tests.Runtime
{

    [TestClass]
    public class StubGeneratorTests
    {

        /// <summary>
        /// Generates the stub class file for the specified class and parses it.
        /// </summary>
        /// <param name="clazz"></param>
        /// <param name="classForwarding"></param>
        /// <param name="includeParameterNames"></param>
        /// <returns></returns>
        static ClassFile Stub(global::java.lang.Class clazz, bool classForwarding = false, bool includeParameterNames = true)
        {
            using var stream = new MemoryStream();
            JVM.Context.StubGenerator.Write(stream, RuntimeJavaType.FromClass(clazz), true, true, true, includeParameterNames, false, classForwarding);
            using var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(stream.ToArray());
            return new ClassFile(JVM.Context.TypeSystem, decoder, clazz.getName(), ClassFileParseOptions.None, []);
        }

        /// <summary>
        /// A stub names the type that it is generated from, and is only forwarded to it if that is wanted. The interface of a
        /// delegate has no type of its own, so it names the delegate.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="type"></param>
        [TestMethod]
        [DataRow("javax.xml.ws.soap.AddressingFeature$Responses", typeof(global::javax.xml.ws.soap.AddressingFeature.Responses))]
        [DataRow("java.lang.Throwable", typeof(global::java.lang.Throwable))]
        [DataRow("java.io.Serializable", typeof(global::java.io.Serializable))]
        [DataRow("cli.System.Action$Method", typeof(System.Action))]
        public void ShouldNameType(string name, System.Type type)
        {
            var stub = Stub(global::java.lang.Class.forName(name));
            stub.ReferencedType.Should().Be(type.AssemblyQualifiedName);
            stub.ForwardedType.Should().BeNull();

            var forwarded = Stub(global::java.lang.Class.forName(name), true);
            forwarded.ReferencedType.Should().Be(type.AssemblyQualifiedName);
            forwarded.ForwardedType.Should().Be(type.AssemblyQualifiedName);
        }

        /// <summary>
        /// An interface can't have native methods, so those that aren't abstract have code: default, static, private and
        /// bridge methods. A class file where they are native is refused when it is read.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="method"></param>
        /// <param name="includeParameterNames"></param>
        [TestMethod]
        [DataRow("java.util.Comparator", "reversed", true)]
        [DataRow("java.util.Comparator", "reversed", false)]
        [DataRow("java.util.Comparator", "naturalOrder", true)]
        [DataRow("java.util.function.Consumer", "lambda$andThen$0", true)]
        [DataRow("com.sun.tools.javap.DisassemblerTool$DisassemblerTask", "call", true)]
        public void MethodOfInterfaceShouldHaveCode(string name, string method, bool includeParameterNames)
        {
            var stub = Stub(global::java.lang.Class.forName(name), includeParameterNames: includeParameterNames);
            stub.Methods.Where(i => i.Name == method && i.IsAbstract == false).Should().ContainSingle().Which.Instructions.Should().NotBeEmpty();
        }

        [TestMethod]
        public void ShouldEncodeClassAnnotationDefaultAsJavaDescriptor()
        {
            // the importer stores the default of XmlElement.type() as an assembly qualified .NET name
            var classFile = Stub(typeof(global::javax.xml.bind.annotation.XmlElement));
            var value = (object[])classFile.Methods.First(i => i.Name == "type").AnnotationDefault;
            value.Should().Equal(AnnotationDefaultAttribute.TAG_CLASS, "Ljavax/xml/bind/annotation/XmlElement$DEFAULT;");
        }

        [TestMethod]
        public void ShouldEncodeClassAnnotationValueAsJavaDescriptor()
        {
            // Addressing is annotated with @WebServiceFeatureAnnotation(id = AddressingFeature.ID, bean = AddressingFeature.class)
            var classFile = Stub(typeof(global::javax.xml.ws.soap.Addressing));
            var annotation = classFile.Annotations.Cast<object[]>().First(i => (string)i[1] == "Ljavax/xml/ws/spi/WebServiceFeatureAnnotation;");

            var index = System.Array.IndexOf(annotation, "bean", 2);
            index.Should().BeGreaterThan(0);
            ((object[])annotation[index + 1]).Should().Equal(AnnotationDefaultAttribute.TAG_CLASS, "Ljavax/xml/ws/soap/AddressingFeature;");
        }

    }

}
