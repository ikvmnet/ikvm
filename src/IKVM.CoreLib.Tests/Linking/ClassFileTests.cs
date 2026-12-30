using System;
using System.Buffers;
using System.IO;
using System.Linq;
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
        [DataRow("", 48)]
        [DataRow("", 52)]
        [DataRow("1a", 48)]
        [DataRow("a-b", 48)]
        [DataRow("a//b", 48)]
        [DataRow("\u0301x", 48)]
        [DataRow("a\u0001", 48)]
        [DataRow("[L1a;", 48)]
        [DataRow("[[L1a;", 48)]
        [DataRow("[L1La;", 48)]
        [DataRow("[La", 48)]
        [DataRow("a\u007f", 48)]
        [DataRow("a\u00b2", 48)]
        [DataRow("a\u20dd", 48)]
        [DataRow("a\u2212", 48)]
        [DataRow("a\u00a0", 48)]
        [DataRow("a\ue000", 48)]
        public void ShouldRefuseClassConstantWithInvalidName(string name, int version)
        {
            FluentActions.Invoking(() => ReadWithClassConstant(name, version)).Should().Throw<ClassFormatException>().WithMessage($"ClassNameTest (Invalid class name \"{name}\")");
        }

        [TestMethod]
        [DataRow("a", 48)]
        [DataRow("1a", 49)]
        [DataRow("p/1a", 48)]
        [DataRow("\u20acPrice", 48)]
        [DataRow("p/\u20acPrice", 48)]
        [DataRow("\u203fTie", 48)]
        [DataRow("\u2167Eight", 48)]
        [DataRow("x\u0301y", 48)]
        [DataRow("a\u0085", 48)]
        [DataRow("\ud835\udc00", 48)]
        [DataRow("[L\u20ac;", 48)]
        [DataRow("[I", 48)]
        [DataRow("/a", 48)]
        [DataRow("a/", 48)]
        [DataRow("/", 48)]
        [DataRow("\u4e2d\u6587", 48)]
        [DataRow("\u01c5", 48)]
        [DataRow("\u02b0", 48)]
        [DataRow("a\u0903", 48)]
        [DataRow("a\u200d", 48)]
        [DataRow("a\0", 48)]
        [DataRow("[[Lp/La;", 48)]
        public void ShouldAcceptClassConstantWithValidName(string name, int version)
        {
            FluentActions.Invoking(() => ReadWithClassConstant(name, version)).Should().NotThrow();
        }

        static void ReadWithClassConstant(string name, int version)
        {
            var builder = new ClassFileBuilder((ushort)version, AccessFlag.Public, "ClassNameTest", "java/lang/Object");
            builder.Constants.GetOrAddClass(name);
            var buffer = new BlobBuilder();
            builder.Serialize(buffer);

            new ClassFile(new TestJvmTypeSystem(false), IKVM.ByteCode.Decoding.ClassFile.Read(buffer.ToArray()), "ClassNameTest", ClassFileParseOptions.None, []);
        }

        /// <summary>
        /// Up to version 48, the name of a field or a method has to be an identifier of Java.
        /// </summary>
        /// <param name="name"></param>
        /// <param name="version"></param>
        /// <param name="isValid"></param>
        [TestMethod]
        [DataRow("\u20acPrice", 48, true)]
        [DataRow("x\u0301y", 48, true)]
        [DataRow("\u0301x", 48, false)]
        [DataRow("1a", 48, false)]
        [DataRow("1a", 49, true)]
        [DataRow("p/a", 48, false)]
        public void NameOfFieldOrMethod(string name, int version, bool isValid)
        {
            var format = new ClassFormatVersion((ushort)version, 0);
            ClassFile.IsValidFieldName(name, format).Should().Be(isValid);
            ClassFile.IsValidMethodName(name, format).Should().Be(isValid);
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
        /// Reads the only method of a class.
        /// </summary>
        /// <param name="code">The bytes of its instructions.</param>
        /// <param name="options"></param>
        /// <returns></returns>
        static Method<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod> ReadMethod(byte[] code, ClassFileParseOptions options)
        {
            var builder = new ClassFileBuilder(49, AccessFlag.Public, "InstructionTest", "java/lang/Object");
            var codeBytes = new BlobBuilder();
            codeBytes.WriteBytes(code);
            var attributes = new AttributeTableBuilder(builder.Constants);
            attributes.Code(1, 1, codeBytes, e => { }, null);
            builder.AddMethod(AccessFlag.Public | AccessFlag.Static, "m", "(I)I", attributes);
            var buffer = new BlobBuilder();
            builder.Serialize(buffer);

            using var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(buffer.ToArray());
            return new ClassFile(new TestJvmTypeSystem(false), decoder, "InstructionTest", options, []).Methods[0];
        }

        /// <summary>
        /// With the second compiler the instructions are only read when something asks for them, but they are the same.
        /// </summary>
        [TestMethod]
        public void InstructionsAreTheSameIfTheyAreReadLater()
        {
            byte[] code = [(byte)OpCode.Iload0, (byte)OpCode.Ifeq, 0, 5, (byte)OpCode.Iconst1, (byte)OpCode.Ireturn, (byte)OpCode.Iconst2, (byte)OpCode.Ireturn];
            var readAtOnce = ReadMethod(code, ClassFileParseOptions.None);
            var readLater = ReadMethod(code, ClassFileParseOptions.Compiler2);

            readLater.Instructions.Select(i => (i.PC, i.NormalizedOpCode, i.Arg1)).Should().Equal(readAtOnce.Instructions.Select(i => (i.PC, i.NormalizedOpCode, i.Arg1)));
            readLater.ExceptionTable.Should().BeEmpty();
            readLater.VerifyError.Should().BeNull();
            readLater.CodeBytes.ToArray().Should().Equal(code);
        }

        /// <summary>
        /// A branch out of the code makes the whole class file malformed. With the second compiler only the method is wrong, because nobody has read its
        /// instructions until something asks for them.
        /// </summary>
        [TestMethod]
        public void BranchOutOfTheCode()
        {
            byte[] code = [(byte)OpCode.Goto, 0x10, 0];
            FluentActions.Invoking(() => ReadMethod(code, ClassFileParseOptions.None)).Should().Throw<ClassFormatException>();

            var method = ReadMethod(code, ClassFileParseOptions.Compiler2);
            method.VerifyError.Should().NotBeNull();
            method.Instructions.Should().BeEmpty();
            method.ExceptionTable.Should().BeEmpty();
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
