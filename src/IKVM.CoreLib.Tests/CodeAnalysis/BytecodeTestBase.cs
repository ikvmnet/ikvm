using System;
using System.Collections.Generic;
using System.Linq;

using IKVM.ByteCode;
using IKVM.ByteCode.Buffers;
using IKVM.ByteCode.Encoding;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Compiler2;
using IKVM.CoreLib.Tests.Linking;

namespace IKVM.CoreLib.Tests.CodeAnalysis;

using ClassFile = ClassFile<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;
using Method = Method<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;

/// <summary>
/// Builds class files. Their methods can use the classes in <see cref="Compiler2.JavaClasses"/>.
/// </summary>
public abstract class BytecodeTestBase
{

    /// <summary>
    /// The class file that is being built.
    /// </summary>
    ClassFileBuilder? _class;

    /// <summary>
    /// The bootstrap methods of the class file, with their arguments.
    /// </summary>
    readonly List<(MethodHandleConstantHandle Method, ConstantHandle[] Arguments)> _bootstrapMethods = [];

    /// <summary>
    /// Gets or sets the class that the method belongs to.
    /// </summary>
    private protected string ClassName { get; set; } = "Subject";

    /// <summary>
    /// Gets or sets the version of the class file. In the default one a method needs no stack map frames, because the analyzer infers the types.
    /// </summary>
    private protected ClassFormatVersion Version { get; set; } = ClassFormatVersion.Java5;

    /// <summary>
    /// Gets or sets whether the class has the field $assertionsDisabled, and a static initializer that sets it. Java compilers add them to a class
    /// with assertions.
    /// </summary>
    private protected bool HasAssertionStatus { get; set; }

    /// <summary>
    /// Gets or sets the string constant that another object takes the place of, as in a class from Unsafe.defineAnonymousClass, or <c>null</c> if there is
    /// none.
    /// </summary>
    private protected string? ReplacedString { get; set; }

    /// <summary>
    /// Gets the type system that class files are linked with.
    /// </summary>
    private protected static TestJvmTypeSystem TypeSystem { get; } = new(importer: false, JavaClassLibrary.Instance, JavaClassLibrary.Instance.Classes);

    #region Constants

    /// <summary>
    /// Gets the constants of the class file that is being built. They are only there while the code of a method is written.
    /// </summary>
    private protected ConstantBuilder Constants => _class?.Constants ?? throw new InvalidOperationException("No class file is being built.");

    /// <summary>
    /// Gets the constant for an int.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    private protected ConstantHandle Int(int value) => Constants.GetOrAddInteger(value);

    /// <summary>
    /// Gets the constant for a long.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    private protected ConstantHandle Long(long value) => Constants.GetOrAddLong(value);

    /// <summary>
    /// Gets the constant for a float.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    private protected ConstantHandle Float(float value) => Constants.GetOrAddFloat(value);

    /// <summary>
    /// Gets the constant for a double.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    private protected ConstantHandle Double(double value) => Constants.GetOrAddDouble(value);

    /// <summary>
    /// Gets the constant for a string.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    private protected ConstantHandle String(string value) => Constants.GetOrAddString(value);

    /// <summary>
    /// Gets the constant for a class.
    /// </summary>
    /// <param name="name">The name with slashes, or the descriptor of an array.</param>
    /// <returns></returns>
    private protected ClassConstantHandle Class(string name) => Constants.GetOrAddClass(name);

    /// <summary>
    /// Gets the constant for a field.
    /// </summary>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    private protected FieldrefConstantHandle Field(string className, string name, string descriptor) => Constants.GetOrAddFieldref(className, name, descriptor);

    /// <summary>
    /// Gets the constant for a method of a class.
    /// </summary>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    private protected MethodrefConstantHandle Method(string className, string name, string descriptor) => Constants.GetOrAddMethodref(className, name, descriptor);

    /// <summary>
    /// Gets the constant for a method of an interface.
    /// </summary>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    private protected InterfaceMethodrefConstantHandle InterfaceMethod(string className, string name, string descriptor) => Constants.GetOrAddInterfaceMethodref(className, name, descriptor);

    /// <summary>
    /// Gets the constant for the method handle of a static method.
    /// </summary>
    /// <param name="className"></param>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <returns></returns>
    private protected MethodHandleConstantHandle StaticMethodHandle(string className, string name, string descriptor) => Constants.GetOrAddMethodHandle(MethodHandleKind.InvokeStatic, Method(className, name, descriptor));

    /// <summary>
    /// Adds a dynamic call site, and gets its constant.
    /// </summary>
    /// <param name="name"></param>
    /// <param name="descriptor"></param>
    /// <param name="bootstrapMethod"></param>
    /// <param name="arguments">The arguments of the bootstrap method that are constants.</param>
    /// <returns></returns>
    private protected InvokeDynamicConstantHandle CallSite(string name, string descriptor, MethodHandleConstantHandle bootstrapMethod, params ConstantHandle[] arguments)
    {
        _bootstrapMethods.Add((bootstrapMethod, arguments));
        return Constants.GetOrAddInvokeDynamic((ushort)(_bootstrapMethods.Count - 1), name, descriptor);
    }

    #endregion

    /// <summary>
    /// Builds a class file, and links it.
    /// </summary>
    /// <param name="options">How the class file is read.</param>
    /// <param name="methods"></param>
    /// <returns></returns>
    private protected ClassFile Link(ClassFileParseOptions options, params TestMethodDefinition[] methods)
    {
        var type = TypeSystem.LoadType(TestTypes.Object, ClassName.Replace('/', '.'), LoadMode.Link);
        var builder = _class = new ClassFileBuilder(Version, AccessFlag.Public | AccessFlag.Super, ClassName, (type.BaseType ?? TestTypes.Object).Name.Replace('.', '/'));

        _bootstrapMethods.Clear();
        foreach (var method in methods)
            AddMethod(builder, method);

        if (HasAssertionStatus)
        {
            builder.AddField(AccessFlag.Static | AccessFlag.Final | AccessFlag.Synthetic, "$assertionsDisabled", "Z");
            if (!methods.Any(i => i.Name == "<clinit>"))
                AddMethod(builder, new(AccessFlag.Static, "<clinit>", "()V", (code, _) => WriteAssertionStatus(code).Return()));
        }

        if (_bootstrapMethods.Count > 0)
            builder.Attributes.BootstrapMethods(e =>
            {
                foreach (var (bootstrapMethod, arguments) in _bootstrapMethods)
                    e.Method(bootstrapMethod, a =>
                    {
                        foreach (var argument in arguments)
                            a.Constant(argument);
                    });
            });

        object?[] replacements = [];
        if (ReplacedString != null)
        {
            var index = String(ReplacedString).Slot;
            replacements = new object?[index + 1];
            replacements[index] = ReplacedString.ToUpperInvariant();
        }

        var bytes = new BlobBuilder();
        builder.Serialize(bytes);
        _class = null;

        var classFile = new ClassFile(TypeSystem, ByteCode.Decoding.ClassFile.Read(bytes.ToArray()), type.Name, options, replacements!);
        classFile.Link(type, LoadMode.Link);
        return classFile;
    }

    /// <summary>
    /// Adds a method to a class file.
    /// </summary>
    /// <param name="builder"></param>
    /// <param name="method"></param>
    static void AddMethod(ClassFileBuilder builder, TestMethodDefinition method)
    {
        var bytes = new BlobBuilder();
        var code = new CodeBuilder(bytes);
        var tables = new MethodTables(code, builder.Constants);
        method.WriteCode(code, tables);

        var codeAttributes = new AttributeTableBuilder(builder.Constants);
        tables.AddAttributes(codeAttributes);
        builder.AddMethod(method.Flags, method.Name, method.Descriptor, new AttributeTableBuilder(builder.Constants).Code((ushort)method.MaxStack, (ushort)method.MaxLocals, bytes, tables.WriteExceptionTable, codeAttributes));
    }

    /// <summary>
    /// Finds a method in a class file.
    /// </summary>
    /// <param name="classFile"></param>
    /// <param name="definition"></param>
    /// <returns>The method in the class file, and in the type system.</returns>
    private protected (Method Method, TestJavaMethod Member) GetMethod(ClassFile classFile, TestMethodDefinition definition)
    {
        var type = TypeSystem.LoadType(TestTypes.Object, ClassName.Replace('/', '.'), LoadMode.Link);
        var method = classFile.Methods.Single(i => i.Name == definition.Name && i.Signature == definition.Descriptor.Replace('/', '.'));
        return (method, new TestJavaMethod(type, method.AccessFlags, method.Name, method.Signature, TypeSystem.GetArgTypeListFromSignature(type, method.Signature, LoadMode.Link), TypeSystem.GetReturnTypeFromSignature(type, method.Signature, LoadMode.Link)));
    }

    /// <summary>
    /// Writes what javac puts at the beginning of a static initializer: <c>$assertionsDisabled = !Subject.class.desiredAssertionStatus();</c>.
    /// </summary>
    /// <param name="code"></param>
    /// <returns></returns>
    private protected CodeBuilder WriteAssertionStatus(CodeBuilder code)
    {
        var enabled = code.DefineLabel();
        var end = code.DefineLabel();

        code.Ldc(Class(ClassName)).InvokeVirtual(Method("java/lang/Class", "desiredAssertionStatus", "()Z")).Ifne(enabled);
        code.Iconst1().Goto(end);
        code.MarkLabel(enabled).Iconst0();
        return code.MarkLabel(end).PutStatic(Field(ClassName, "$assertionsDisabled", "Z"));
    }

}
