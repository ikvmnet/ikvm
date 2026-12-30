using System;
using System.Collections.Generic;
using System.Linq;

using IKVM.ByteCode;
using IKVM.ByteCode.Buffers;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Compiler;
using IKVM.Runtime;

using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Verification;

namespace IKVM.Tests.Runtime
{

    using StackMapTable = IKVM.CoreLib.CodeAnalysis.StackMapTable;
    using ClassFile = ClassFile<RuntimeJvmTypeSystem, RuntimeJavaType, RuntimeJavaMember, RuntimeJavaField, RuntimeJavaMethod>;
    using CodeInfo = CodeInfo<RuntimeJvmTypeSystem, RuntimeJavaType>;
    using LocalVarInfo = LocalVarInfo<RuntimeJvmTypeSystem, RuntimeJvmTypeSystem, RuntimeJavaType, RuntimeJavaMember, RuntimeJavaField, RuntimeJavaMethod>;
    using Method = Method<RuntimeJvmTypeSystem, RuntimeJavaType, RuntimeJavaMember, RuntimeJavaField, RuntimeJavaMethod>;
    using VerificationType = VerificationType<RuntimeJavaType>;

    /// <summary>
    /// Simple <see cref="java.lang.ClassLoader"/> implementation that defines a class from bytes.
    /// </summary>
    class ByteArrayClassLoader : java.lang.ClassLoader
    {

        public java.lang.Class Define(string name, byte[] bytes)
        {
            return defineClass(name, bytes, 0, bytes.Length);
        }

    }

    /// <summary>
    /// Builds a test class. Every class gets a static method 'f()V' that can be called to produce an instruction that
    /// can throw, and a static method 'h(Ljava/lang/Throwable;)V' that consumes an exception.
    /// </summary>
    class TestClassBuilder
    {

        readonly ClassFileBuilder builder;
        readonly ushort majorVersion;

        public TestClassBuilder(string name, params string[] interfaces) :
            this(name, AccessFlag.Public, 49, interfaces)
        {

        }

        /// <summary>
        /// Builds a class or interface with the given access flags and class file major version that extends
        /// java.lang.Object and implements the given interfaces.
        /// </summary>
        public TestClassBuilder(string name, AccessFlag flags, ushort majorVersion, params string[] interfaces) :
            this(name, "java/lang/Object", flags, majorVersion, interfaces)
        {

        }

        TestClassBuilder(string name, string superName, AccessFlag flags, ushort majorVersion, string[] interfaces)
        {
            Name = name;
            this.majorVersion = majorVersion;
            builder = new ClassFileBuilder(majorVersion, flags, name, superName);
            foreach (var i in interfaces)
                builder.AddInterface(i);

            AddMethod("f", "()V", 0, 0, (code, handlers) => code.Return());
            AddMethod("h", "(Ljava/lang/Throwable;)V", 0, 1, (code, handlers) => code.Return());
        }

        /// <summary>
        /// Builds a public class that extends the given class.
        /// </summary>
        public static TestClassBuilder Extending(string superName, string name) => new(name, superName, AccessFlag.Public, 49, []);

        public string Name { get; }

        public ConstantBuilder Constants => builder.Constants;

        /// <summary>
        /// Gets the attributes of the class, such as BootstrapMethods.
        /// </summary>
        public AttributeTableBuilder Attributes => builder.Attributes;

        public MethodrefConstantHandle F => Constants.GetOrAddMethodref(Name, "f", "()V");

        public MethodrefConstantHandle H => Constants.GetOrAddMethodref(Name, "h", "(Ljava/lang/Throwable;)V");

        public ClassConstantHandle Class(string name) => Constants.GetOrAddClass(name);

        /// <summary>
        /// Adds a public static method.
        /// </summary>
        public void AddMethod(string name, string signature, ushort maxStack, ushort maxLocals, Action<CodeBuilder, List<(ushort Start, ushort End, ushort Handler, ClassConstantHandle CatchType)>> emit)
        {
            AddMethod(AccessFlag.Public | AccessFlag.Static, name, signature, maxStack, maxLocals, emit);
        }

        /// <summary>
        /// Adds a method.
        /// </summary>
        /// <param name="codeAttributes">Adds the attributes of the Code attribute, such as a LineNumberTable, or <c>null</c> for none.</param>
        public void AddMethod(AccessFlag flags, string name, string signature, ushort maxStack, ushort maxLocals, Action<CodeBuilder, List<(ushort Start, ushort End, ushort Handler, ClassConstantHandle CatchType)>> emit, Action<AttributeTableBuilder> codeAttributes = null)
        {
            var buffer = new BlobBuilder();
            var handlers = new List<(ushort Start, ushort End, ushort Handler, ClassConstantHandle CatchType)>();
            emit(new CodeBuilder(buffer), handlers);

            // since Java 7 every exception handler needs a stack map frame
            var needsFrames = majorVersion >= 51 && handlers.Count > 0;

            AttributeTableBuilder codeAttributeTable = null;
            if (codeAttributes != null || needsFrames)
            {
                codeAttributeTable = new AttributeTableBuilder(builder.Constants);
                if (needsFrames)
                    AddHandlerFrames(codeAttributeTable, handlers);

                codeAttributes?.Invoke(codeAttributeTable);
            }

            var attributes = new AttributeTableBuilder(builder.Constants);
            attributes.Code(maxStack, maxLocals, buffer, e =>
            {
                foreach (var h in handlers)
                    e = e.Exception(h.Start, h.End, h.Handler, h.CatchType);
            }, codeAttributeTable);

            builder.AddMethod(flags, name, signature, attributes);
        }

        /// <summary>
        /// Adds a StackMapTable attribute with a frame for each exception handler. The local variables are those at the beginning of the method, and
        /// the exception is on the operand stack.
        /// </summary>
        /// <param name="attributes"></param>
        /// <param name="handlers"></param>
        void AddHandlerFrames(AttributeTableBuilder attributes, List<(ushort Start, ushort End, ushort Handler, ClassConstantHandle CatchType)> handlers)
        {
            var frames = handlers.Select(h => (h.Handler, Type: h.CatchType.IsNil ? Class("java/lang/Throwable") : h.CatchType)).Distinct().OrderBy(f => f.Handler).ToArray();

            var table = new List<byte>();
            writeUInt16(frames.Length);
            for (int i = 0; i < frames.Length; i++)
            {
                table.Add(StackMapTable.SameLocalsOneStackItemFrameExtended);
                writeUInt16(i == 0 ? frames[i].Handler : frames[i].Handler - frames[i - 1].Handler - 1);
                table.Add((byte)VerificationTypeInfoKind.Object);
                writeUInt16(frames[i].Type.Slot);
            }

            attributes.Attribute("StackMapTable", table.ToArray());

            void writeUInt16(int value) => table.AddRange([(byte)(value >> 8), (byte)value]);
        }

        /// <summary>
        /// Adds a field.
        /// </summary>
        public void AddField(AccessFlag flags, string name, string descriptor)
        {
            builder.AddField(flags, name, descriptor, new AttributeTableBuilder(builder.Constants));
        }

        /// <summary>
        /// Adds a public default constructor.
        /// </summary>
        public void AddDefaultConstructor()
        {
            AddMethod(AccessFlag.Public, "<init>", "()V", 1, 1, (code, handlers) => code
                .Aload0()
                .InvokeSpecial(Constants.GetOrAddMethodref("java/lang/Object", "<init>", "()V"))
                .Return());
        }

        public byte[] ToArray()
        {
            var buffer = new BlobBuilder();
            builder.Serialize(buffer);
            return buffer.ToArray();
        }

        /// <param name="options">What to parse in addition to what the runtime does.</param>
        /// <param name="replacements">What takes the place of constants, by their index. Only the analyzer sees it.</param>
        public LoadedClass Load(ClassFileParseOptions options = ClassFileParseOptions.None, object[] replacements = null)
        {
            return LoadedClass.Load(new ByteArrayClassLoader(), Name, ToArray(), options, replacements);
        }

        /// <summary>
        /// Defines the class in the given class loader, so that classes defined in it later can refer to this one.
        /// </summary>
        public LoadedClass Load(ByteArrayClassLoader loader)
        {
            return LoadedClass.Load(loader, Name, ToArray());
        }

    }

    /// <summary>
    /// A class that has been defined in the runtime, along with a separately parsed copy of its class file that the
    /// analyzer is free to patch.
    /// </summary>
    sealed class LoadedClass
    {

        public static LoadedClass Load(string name, byte[] bytes)
        {
            return Load(new ByteArrayClassLoader(), name, bytes);
        }

        /// <summary>
        /// Defines a class, and parses the class file once more for the analyzer.
        /// </summary>
        /// <param name="loader"></param>
        /// <param name="name"></param>
        /// <param name="bytes"></param>
        /// <param name="options">What to parse in addition to what the runtime does.</param>
        /// <param name="replacements">What takes the place of constants for the analyzer, by their index, or <c>null</c> if all of them stay.</param>
        /// <returns></returns>
        public static LoadedClass Load(ByteArrayClassLoader loader, string name, byte[] bytes, ClassFileParseOptions options = ClassFileParseOptions.None, object[] replacements = null)
        {
            var javaClass = loader.Define(name, bytes);
            var type = RuntimeJavaType.FromClass(javaClass);
            using var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(bytes);
            var classFile = new ClassFile(JVM.Context.TypeSystem, decoder, name, type.ClassLoader.ClassFileParseOptions | options, replacements ?? []);
            classFile.Link(type, LoadMode.Link);
            return new LoadedClass(javaClass, type, classFile);
        }

        LoadedClass(java.lang.Class javaClass, RuntimeJavaType type, ClassFile classFile)
        {
            JavaClass = javaClass;
            Type = type;
            ClassFile = classFile;
        }

        public java.lang.Class JavaClass { get; }

        public RuntimeJavaType Type { get; }

        public ClassFile ClassFile { get; }

        /// <summary>
        /// Gets the compiled .NET type. This compiles every method of the class.
        /// </summary>
        public Type GetRuntimeType()
        {
            return global::ikvm.runtime.Util.getRuntimeTypeFromClass(JavaClass);
        }

        /// <summary>
        /// Defines a class with <c>Unsafe.defineAnonymousClass</c>. This class is its host, so it may use the private members.
        /// </summary>
        /// <param name="guest">The class file.</param>
        /// <returns>The class. It isn't compiled yet.</returns>
        public java.lang.Class DefineAnonymousClass(byte[] guest)
        {
            var theUnsafe = ((java.lang.Class)typeof(global::sun.misc.Unsafe)).getDeclaredField("theUnsafe");
            theUnsafe.setAccessible(true);
            return ((global::sun.misc.Unsafe)theUnsafe.get(null)).defineAnonymousClass(JavaClass, guest, null);
        }

        /// <summary>
        /// Defines a class like this, and compiles it.
        /// </summary>
        /// <param name="guest"></param>
        /// <returns>The compiled .NET type.</returns>
        public Type DefineAnonymousClass(TestClassBuilder guest) => global::ikvm.runtime.Util.getRuntimeTypeFromClass(DefineAnonymousClass(guest.ToArray()));

        public AnalyzedMethod GetMethod(string name, string signature)
        {
            signature = signature.Replace('/', '.');
            var method = ClassFile.Methods.Single(i => i.Name == name && i.Signature == signature);
            var javaMethod = Type.GetMethod(name, signature, false);
            javaMethod.Link();
            return new AnalyzedMethod(this, method, javaMethod);
        }

    }

    /// <summary>
    /// A method of a <see cref="LoadedClass"/> and the results of analyzing it.
    /// </summary>
    sealed class AnalyzedMethod
    {

        public AnalyzedMethod(LoadedClass clazz, Method method, RuntimeJavaMethod javaMethod)
        {
            Class = clazz;
            Method = method;
            JavaMethod = javaMethod;
        }

        public LoadedClass Class { get; }

        public Method Method { get; }

        public RuntimeJavaMethod JavaMethod { get; }

        public Instruction[] Instructions => Method.Instructions;

        public CodeInfo CodeInfo { get; private set; }

        public UntangledExceptionTable Exceptions { get; private set; }

        public List<string> Errors { get; private set; }

        /// <summary>
        /// Creates the analyzer, which verifies the method.
        /// </summary>
        public MethodAnalyzer CreateAnalyzer()
        {
            return JVM.Context.MethodAnalyzerFactory.Create(Class.Type, Class.Type, JavaMethod, Class.ClassFile, Method, Class.Type.ClassLoader);
        }

        /// <summary>
        /// Runs the analysis in the same order as the compiler.
        /// </summary>
        public AnalyzedMethod Analyze()
        {
            var analyzer = CreateAnalyzer();
            Exceptions = MethodAnalyzer.UntangleExceptionBlocks(JVM.Context, Class.ClassFile, Method);
            CodeInfo = analyzer.GetCodeInfoAndErrors(Exceptions, out var errors);
            Errors = errors;
            return this;
        }

        /// <summary>
        /// Runs the local variable analysis the compiler performs after <see cref="Analyze"/>.
        /// </summary>
        public LocalVarInfo AnalyzeLocals()
        {
            return AnalyzeLocals(Class.Type.ClassLoader.EmitSymbols);
        }

        public LocalVarInfo AnalyzeLocals(bool emitSymbols)
        {
            return new LocalVarInfo(CodeInfo, Method, Exceptions, emitSymbols);
        }

        public InstructionFlags[] Reachability(int initialInstructionIndex = 0, bool skipFaultBlocks = false)
        {
            return MethodAnalyzer.ComputePartialReachability(CodeInfo, Instructions, Exceptions, initialInstructionIndex, skipFaultBlocks);
        }

        public (int Start, int End, int Handler, int Ordinal)[] ExceptionEntries()
        {
            var l = new (int, int, int, int)[Exceptions.Length];
            for (int i = 0; i < l.Length; i++)
                l[i] = (Exceptions[i].StartIndex, Exceptions[i].EndIndex, Exceptions[i].HandlerIndex, Exceptions[i].Ordinal);

            return l;
        }

        /// <summary>
        /// Describes the verifier state on entry to each instruction, as <c>stack|locals</c> with the stack listed from
        /// bottom to top, or <c>-</c> for an instruction that has no state. This is the only part of the tests that knows
        /// how the analyzer represents verification types, so that the tests survive changes to that representation.
        /// </summary>
        public string[] Frames()
        {
            var frames = new string[Instructions.Length];
            for (int pc = 0; pc < frames.Length; pc++)
            {
                if (CodeInfo.HasState(pc) == false)
                {
                    frames[pc] = "-";
                    continue;
                }

                var height = CodeInfo.GetStackHeight(pc);
                var stack = new string[height];
                for (int pos = 0; pos < height; pos++)
                {
                    var name = FormatType(CodeInfo.GetRawStackType(pc, pos));
                    if (CodeInfo.IsStackTypeExtendedDouble(pc, pos) || CodeInfo.IsStackTypeExtendedFloat(pc, pos))
                        name += "!";

                    stack[height - 1 - pos] = name;
                }

                var locals = new string[Method.MaxLocals];
                for (int i = 0; i < locals.Length; i++)
                    locals[i] = FormatType(CodeInfo.GetLocalType(pc, i));

                frames[pc] = string.Join(",", stack) + "|" + string.Join(",", locals);
            }

            return frames;
        }

        static string FormatType(VerificationType type)
        {
            if (type.IsUninitializedNew)
                return "new@" + type.Index + ":" + type.Type.Name;
            if (type.IsThis)
                return "this:" + type.Type.Name;
            if (type.IsFaultBlockException)
                return "fault@" + type.Index;
            if (type.IsReference && type.Type.IsUnloadable)
                return "unloadable:" + type.Type.Name;
            if (type.IsReference)
                return type.Type.Name;

            return type.ToString();
        }

    }

}
