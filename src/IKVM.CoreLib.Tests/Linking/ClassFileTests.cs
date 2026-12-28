using System.Buffers;
using System.IO;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.ByteCode.Buffers;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Linking;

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
            new ClassFile(new TestJvmTypeSystem(false), IKVM.ByteCode.Decoding.ClassFile.Read(Path.Combine("Linking", "classes", "classfiletests", "ClassFileTests0.class")), "classfiletests.ClassFileTests0", ClassFileParseOptions.None, []);
        }

        [TestMethod]
        public void InstructionsDoNotContainDataFromPreviouslyParsedCode()
        {
            // instructions are parsed into a pooled array, so put junk into the pooled arrays first
            for (int size = 16; size <= 1024; size *= 2)
            {
                var junk = ArrayPool<Instruction<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>>.Shared.Rent(size);
                for (int i = 0; i < junk.Length; i++)
                    junk[i].PatchOpCode(NormalizedOpCode.Iinc, 123, 456);

                ArrayPool<Instruction<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>>.Shared.Return(junk);
            }

            var builder = new ClassFileBuilder(49, AccessFlag.Public, "InstructionPoolTest", "java/lang/Object");
            var code = new BlobBuilder();
            new CodeBuilder(code).AconstNull().Pop().Return();
            var attributes = new AttributeTableBuilder(builder.Constants);
            attributes.Code(1, 0, code, e => { }, null);
            builder.AddMethod(AccessFlag.Public | AccessFlag.Static, "m", "()V", attributes);
            var buffer = new BlobBuilder();
            builder.Serialize(buffer);

            using var classFile = new ClassFile(new TestJvmTypeSystem(false), IKVM.ByteCode.Decoding.ClassFile.Read(buffer.ToArray()), "InstructionPoolTest", ClassFileParseOptions.None, []);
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

    }

}
