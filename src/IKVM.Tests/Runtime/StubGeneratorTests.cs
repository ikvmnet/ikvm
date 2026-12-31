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
        /// <returns></returns>
        static ClassFile Stub(global::java.lang.Class clazz)
        {
            using var stream = new MemoryStream();
            JVM.Context.StubGenerator.Write(stream, RuntimeJavaType.FromClass(clazz), true, true, true, true, false);
            using var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(stream.ToArray());
            return new ClassFile(JVM.Context.TypeSystem, decoder, clazz.getName(), ClassFileParseOptions.None, []);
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

        /// <summary>
        /// javac needs these annotations to accept the annotation type of a .NET attribute, also more than once on the same element.
        /// </summary>
        [TestMethod]
        public void ShouldEncodeAnnotationsOfAttributeAnnotation()
        {
            var classFile = Stub(global::java.lang.Class.forName("cli.System.Diagnostics.ConditionalAttribute$Annotation"));
            classFile.Annotations.Cast<object[]>().Select(i => (string)i[1]).Should().Equal("Ljava/lang/annotation/Retention;", "Ljava/lang/annotation/Target;", "Ljava/lang/annotation/Repeatable;");
        }

        /// <summary>
        /// javac needs a default value for each property of a .NET attribute to let programs leave it out.
        /// </summary>
        [TestMethod]
        public void ShouldEncodeUnspecifiedValuesOfAttributeAnnotation()
        {
            var classFile = Stub(global::java.lang.Class.forName("cli.System.Runtime.InteropServices.MarshalAsAttribute$Annotation"));

            object GetDefault(string name) => classFile.Methods.First(i => i.Name == name).AnnotationDefault;
            GetDefault("value").Should().BeNull();
            GetDefault("SizeConst").Should().Be(0);
            GetDefault("SizeParamIndex").Should().Be((short)0);
            GetDefault("MarshalType").Should().Be("");
            ((object[])GetDefault("MarshalTypeRef")).Should().Equal(AnnotationDefaultAttribute.TAG_CLASS, "Likvm/internal/__unspecified;");
            ((object[])GetDefault("ArraySubType")).Should().Equal(AnnotationDefaultAttribute.TAG_ENUM, "Lcli/System/Runtime/InteropServices/UnmanagedType$__Enum;", "__unspecified");
        }

    }

}
