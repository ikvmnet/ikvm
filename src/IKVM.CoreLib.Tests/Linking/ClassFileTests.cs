using System;
using System.Buffers;
using System.IO;
using System.Runtime.CompilerServices;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Buffers;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.CoreLib.Tests.Linking
{

    using ClassFile = ClassFile<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;

    [TestClass]
    public class ClassFileTests
    {

        [TestMethod]
        public void IsValidFieldDescriptor()
        {
            ClassFile.IsValidFieldDescriptor("").Should().BeFalse();
            ClassFile.IsValidFieldDescriptor("L").Should().BeFalse();
            ClassFile.IsValidFieldDescriptor("L;").Should().BeFalse();
            ClassFile.IsValidFieldDescriptor("Lcom;").Should().BeTrue();
            ClassFile.IsValidFieldDescriptor("Lcom;A").Should().BeFalse();
            ClassFile.IsValidFieldDescriptor("B").Should().BeTrue();
            ClassFile.IsValidFieldDescriptor("Z").Should().BeTrue();
            ClassFile.IsValidFieldDescriptor("C").Should().BeTrue();
            ClassFile.IsValidFieldDescriptor("S").Should().BeTrue();
            ClassFile.IsValidFieldDescriptor("I").Should().BeTrue();
            ClassFile.IsValidFieldDescriptor("J").Should().BeTrue();
            ClassFile.IsValidFieldDescriptor("F").Should().BeTrue();
            ClassFile.IsValidFieldDescriptor("D").Should().BeTrue();
            ClassFile.IsValidFieldDescriptor("Q").Should().BeFalse();
            ClassFile.IsValidFieldDescriptor("B ").Should().BeFalse();
        }

        [TestMethod]
        public void IsValidMethodDescriptor()
        {
            ClassFile.IsValidMethodDescriptor("").Should().BeFalse();
            ClassFile.IsValidMethodDescriptor("()V").Should().BeTrue();
        }

        [TestMethod]
        public void CanLoadClassFile()
        {
            using var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(Path.Combine("Linking", "classes", "classfiletests", "ClassFileTests0.class"));
            new ClassFile(new TestJvmTypeSystem(false), decoder, "classfiletests.ClassFileTests0", ClassFileParseOptions.None, []);
        }

        [TestMethod]
        public void InstructionsDoNotContainDataFromPreviouslyParsedCode()
        {
            // instructions are parsed into a pooled array, so put junk into the pooled arrays first
            for (int size = 16; size <= 1024; size *= 2)
            {
                var junk = ArrayPool<Instruction>.Shared.Rent(size);
                for (int i = 0; i < junk.Length; i++)
                    junk[i].PatchOpCode(NormalizedOpCode.Iinc, 123, 456);

                ArrayPool<Instruction>.Shared.Return(junk);
            }

            var builder = new ClassFileBuilder(49, AccessFlag.Public, "InstructionPoolTest", "java/lang/Object");
            var code = new BlobBuilder();
            new CodeBuilder(code).AconstNull().Pop().Return();
            var attributes = new AttributeTableBuilder(builder.Constants);
            attributes.Code(1, 0, code, e => { }, null);
            builder.AddMethod(AccessFlag.Public | AccessFlag.Static, "m", "()V", attributes);
            var buffer = new BlobBuilder();
            builder.Serialize(buffer);

            using var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(buffer.ToArray());
            var classFile = new ClassFile(new TestJvmTypeSystem(false), decoder, "InstructionPoolTest", ClassFileParseOptions.None, []);
            var instructions = classFile.Methods[0].Instructions;

            // three instructions and the terminating nop, none of which have operands
            instructions.Should().HaveCount(4);
            foreach (var instruction in instructions)
            {
                instruction.Arg1.Should().Be(0);
                instruction.Arg2.Should().Be(0);
            }
        }

        /// <summary>
        /// Builds a class 'pkg.Subject' whose constant pool has a long and a double, which take two slots each, before the
        /// given UTF-8 constant.
        /// </summary>
        static byte[] BuildSubject(string constant)
        {
            var builder = new ClassFileBuilder(49, AccessFlag.Public, "pkg/Subject", "java/lang/Object");
            builder.Constants.GetOrAddLong(0x0102030405060708);
            builder.Constants.GetOrAddDouble(1.5);
            builder.Constants.GetOrAddUtf8(constant);
            var buffer = new BlobBuilder();
            builder.Serialize(buffer);
            return buffer.ToArray();
        }

        [TestMethod]
        [DataRow("Likvm/lang/ReferenceClass;", true)]
        [DataRow("ikvm/lang/ReferenceClass", false)]
        [DataRow("IKVM.NET.Assembly", true)]
        [DataRow("IKVM.NET.Assembl", false)]
        [DataRow("IKVM.NET.Assembly2", false)]
        [DataRow("ikvm.net.assembly", false)]
        [DataRow("IKVM.NET.Assembl\u00FF", false)]
        [DataRow("", false)]
        public void GetClassNameTellsStubsFromClasses(string constant, bool expected)
        {
            // the class does not have to start at the start of the array
            var bytes = BuildSubject(constant);
            var buffer = new byte[bytes.Length + 8];
            bytes.CopyTo(buffer, 4);

            ClassFile.GetClassName(buffer, 4, bytes.Length, out var isstub).Should().Be("pkg.Subject");
            isstub.Should().Be(expected);
        }

        /// <summary>
        /// Builds a class 'pkg.Subject' with an annotation that only the compiler and the runtime see.
        /// </summary>
        static byte[] BuildAnnotatedSubject(string annotation, string value)
        {
            var builder = new ClassFileBuilder(52, AccessFlag.Public, "pkg/Subject", "java/lang/Object");
            var blob = new BlobBuilder();
            new AnnotationTableEncoder(blob).Annotation(builder.Constants.GetOrAddUtf8(annotation), e => e.String(builder.Constants.GetOrAddUtf8("value"), builder.Constants.GetOrAddUtf8(value)));
            builder.Attributes.Attribute(AttributeName.RuntimeInvisibleAnnotations, blob);
            var buffer = new BlobBuilder();
            builder.Serialize(buffer);
            return buffer.ToArray();
        }

        [TestMethod]
        [DataRow("Likvm/lang/ReferenceClass;", "Example.Type, Example", null)]
        [DataRow("Likvm/lang/ClassForwardedTo;", null, "Example.Type, Example")]
        [DataRow("Lexample/ClassForwardedTo;", null, null)]
        public void TypeIsReadFromAnnotation(string annotation, string referencedType, string forwardedType)
        {
            using var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(BuildAnnotatedSubject(annotation, "Example.Type, Example"));
            var classFile = new ClassFile(new TestJvmTypeSystem(false), decoder, "pkg.Subject", ClassFileParseOptions.None, []);
            classFile.ReferencedType.Should().Be(referencedType);
            classFile.ForwardedType.Should().Be(forwardedType);
        }

        /// <summary>
        /// A class file does not keep the decoder that it was read with, so the decoder can be collected while the
        /// class file is in use.
        /// </summary>
        [TestMethod]
        public void ClassFileDoesNotKeepItsDecoder()
        {
            var (classFile, decoder) = Create();
            GC.Collect();
            decoder.IsAlive.Should().BeFalse();
            GC.KeepAlive(classFile);

            [MethodImpl(MethodImplOptions.NoInlining)]
            static (ClassFile, WeakReference) Create()
            {
                using var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(BuildSubject("text"));
                return (new ClassFile(new TestJvmTypeSystem(false), decoder, "pkg.Subject", ClassFileParseOptions.None, []), new WeakReference(decoder));
            }
        }

        /// <summary>
        /// A class file can be used after its decoder is disposed: its names and its version are there, it can be
        /// linked, and it has its constants.
        /// </summary>
        [TestMethod]
        public void ClassFileIsCompleteWithoutItsDecoder()
        {
            var type = new TestJavaType("pkg.Subject", TestTypes.Object);
            ClassFile classFile;
            using (var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(BuildSubject("text")))
                classFile = new ClassFile(new TestJvmTypeSystem(false, type), decoder, "pkg.Subject", ClassFileParseOptions.None, []);

            classFile.Name.Should().Be("pkg.Subject");
            classFile.SuperClass.Name.Should().Be("java.lang.Object");
            classFile.MajorVersion.Should().Be(49);
            classFile.Link(type, LoadMode.Link);

            // the slots after a long and a double are empty
            var values = classFile.GetConstantPool();
            foreach (var value in new object[] { 0x0102030405060708, 1.5 })
            {
                var slot = Array.IndexOf(values, value);
                slot.Should().BePositive();
                values[slot + 1].Should().BeNull();
            }
        }

    }

}
