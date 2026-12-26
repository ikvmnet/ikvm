using System.Linq;
using System.Reflection;

using IKVM.Attributes;
using IKVM.ByteCode;
using IKVM.CoreLib.Linking;
using IKVM.CoreLib.Runtime;
using IKVM.CoreLib.Tests.Linking;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

using ClassFile = ClassFile<TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod>;
using Compiler = Compiler<FakeCompilerSystem, FakeCompilingClass, TestJvmTypeSystem, TestJvmTypeSystem, TestJavaType, TestJavaMember, TestJavaField, TestJavaMethod, CodeEmitter, System.Type, FieldInfo, MethodBase>;

/// <summary>
/// Compiles methods against <see cref="FakeCompilerSystem"/>, and compares their IL with the snapshots that
/// <see cref="CompilerTests"/> records from the runtime.
/// </summary>
/// <remarks>
/// The type system needs no booted runtime, but the module initializer of IKVM.Runtime still boots it in this test
/// project.
/// </remarks>
[TestClass]
public class CompilerListingTests
{

    const BindingFlags AllDeclared = BindingFlags.DeclaredOnly | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;

    /// <summary>
    /// Compiles the method with the given name of the class that <paramref name="builder"/> builds to a new .NET type, and
    /// formats its IL.
    /// </summary>
    static string Compile(TestClassBuilder builder, string name)
    {
        var context = new FakeContext();
        using var decoder = IKVM.ByteCode.Decoding.ClassFile.Read(builder.ToArray());
        var classFile = new ClassFile(context.Jvm, decoder, builder.Name, ClassFileParseOptions.LineNumberTable, []);
        var m = classFile.Methods.Single(i => i.Name == name);

        var typeBuilder = context.ModuleBuilder.DefineType(builder.Name, TypeAttributes.Public | TypeAttributes.Class);
        var type = new TestJavaType(builder.Name, TestTypes.Object);
        var method = new TestJavaMethod(type, m.AccessFlags, name, m.Signature, context.Jvm.GetArgTypeListFromSignature(type, m.Signature, LoadMode.Link), context.Jvm.GetReturnTypeFromSignature(type, m.Signature, LoadMode.Link));
        context.ClrTypes.Add(type, typeBuilder);

        var system = new FakeCompilerSystem(context);
        var methodBuilder = typeBuilder.DefineMethod(name, MethodAttributes.Assembly | MethodAttributes.Static, system.TypeAsSignatureType(method.ReturnType), method.Parameters.Select(i => system.TypeAsSignatureType(i)).ToArray());
        var il = context.Runtime.CodeEmitterFactory.Create(methodBuilder);
        Compiler.Compile(system, new FakeCompilingClass(), null, type, method, classFile, m, il, false, true, out _);
        il.DoEmit();

        var lineNumbers = new LineNumberTableAttribute(il.GetLineNumberTable());
        var created = typeBuilder.CreateType();
        return ILFormatter.Format(created.GetMethod(name, AllDeclared), created, lineNumbers.GetLineNumber);
    }

    /// <summary>
    /// The arithmetic instructions for 'int'. A divisor of -1 is treated separately, because the CLR throws an
    /// exception where Java overflows silently.
    /// </summary>
    [TestMethod]
    public void Arithmetic()
    {
        // what javac writes for line 17 of the source in CompilerTests:
        // static int arithmetic(int a, int b) { return ((a + b) * (a - b) / b % 7) << 2 >> 1 >>> 1 ^ a | b & ~a; }
        var builder = new TestClassBuilder("CompilerSnapshotTest");
        builder.AddMethod(AccessFlag.Static, "arithmetic", "(II)I", 4, 2, (code, handlers) => code
            .Iload0().Iload1().Iadd()
            .Iload0().Iload1().Isub()
            .Imul()
            .Iload1().Idiv()
            .Bipush(7).Irem()
            .Iconst2().Ishl()
            .Iconst1().Ishr()
            .Iconst1().Iushr()
            .Iload0().Ixor()
            .Iload1().Iload0().IconstM1().Ixor().Iand()
            .Ior()
            .Ireturn(),
            attributes => attributes.LineNumberTable(e => e.LineNumber(0, 17)));

        SnapshotAssert.MatchRecorded("CompilerSnapshotTest.arithmetic", Compile(builder, "arithmetic"));
    }

}
