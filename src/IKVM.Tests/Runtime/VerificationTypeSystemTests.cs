using System.Linq;

using FluentAssertions;

using IKVM.CoreLib.CodeAnalysis;
using IKVM.Runtime;
using IKVM.Runtime.Compiler2;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

using VerificationType = VerificationType<RuntimeJvmType>;
using VerificationTypeSystem = VerificationTypeSystem<RuntimeMethodCompilerContext, RuntimeJvmType>;

/// <summary>
/// The types of the second verifier (JVMS 4.10.1.2), with the classes of the running JVM.
/// </summary>
[TestClass]
public class VerificationTypeSystemTests
{

    /// <summary>
    /// Loads a class whose code names other classes, and gets their types. A class that doesn't exist has a type, too.
    /// </summary>
    /// <param name="classNames">The names as class files contain them.</param>
    /// <returns></returns>
    static (VerificationTypeSystem System, VerificationType[] Types) Load(params string[] classNames)
    {
        var builder = new TestClassBuilder("VerificationTypes");
        var constants = classNames.Select(builder.Class).ToArray();
        builder.AddMethod("m", "()V", 1, 0, (code, handlers) =>
        {
            foreach (var constant in constants)
                code.AconstNull().Checkcast(constant).Pop();

            code.Return();
        });

        var loaded = builder.Load();
        var context = new RuntimeMethodCompilerContext(new(JVM.Context, null, loaded.ClassFile, (RuntimeByteCodeJavaType)loaded.Type, null));
        var system = new VerificationTypeSystem(context);
        return (system, constants.Select(constant => system.GetVerificationType(context.GetClass(constant))).ToArray());
    }

    /// <summary>
    /// Every value of the first type is one of the second type.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    [TestMethod]
    [DataRow("java/lang/String", "java/lang/String")]
    [DataRow("java/lang/String", "java/lang/Object")]
    [DataRow("java/lang/String", "java/lang/CharSequence")]
    [DataRow("java/util/ArrayList", "java/util/AbstractCollection")]
    [DataRow("java/util/ArrayList", "java/util/Collection")]
    [DataRow("java/util/List", "java/lang/Object")]
    [DataRow("[I", "java/lang/Object")]
    [DataRow("[I", "java/lang/Cloneable")]
    [DataRow("[Ljava/lang/String;", "java/io/Serializable")]
    [DataRow("[Ljava/lang/String;", "[Ljava/lang/Object;")]
    [DataRow("[Ljava/util/ArrayList;", "[Ljava/util/List;")]
    [DataRow("[[I", "[Ljava/lang/Object;")]
    [DataRow("[[I", "[Ljava/lang/Cloneable;")]
    public void Assignable(string source, string target)
    {
        var (system, types) = Load(source, target);
        system.GetAssignability(types[0], types[1]).Should().Be(Assignability.Assignable);
    }

    /// <summary>
    /// The verifier accepts every object but an array for an interface, and a class that can't be loaded for every other one. For .NET the compiler has
    /// to check it.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    [TestMethod]
    [DataRow("java/lang/Object", "java/util/List")]
    [DataRow("java/lang/String", "java/util/List")]
    [DataRow("java/util/Set", "java/util/List")]
    [DataRow("[Ljava/lang/Object;", "[Ljava/util/List;")]
    [DataRow("does/not/Exist", "java/lang/String")]
    [DataRow("java/lang/String", "does/not/Exist")]
    [DataRow("[I", "does/not/Exist")]
    [DataRow("[Ldoes/not/Exist;", "[Ljava/lang/String;")]
    [DataRow("[[I", "[Ldoes/not/Exist;")]
    public void Unchecked(string source, string target)
    {
        var (system, types) = Load(source, target);
        system.GetAssignability(types[0], types[1]).Should().Be(Assignability.Unchecked);
    }

    /// <summary>
    /// The verifier refuses it.
    /// </summary>
    /// <param name="source"></param>
    /// <param name="target"></param>
    [TestMethod]
    [DataRow("java/lang/Object", "java/lang/String")]
    [DataRow("java/lang/String", "java/lang/Integer")]
    [DataRow("java/util/List", "java/util/ArrayList")]
    [DataRow("[I", "[J")]
    [DataRow("[B", "[Z")]
    [DataRow("[I", "[Ljava/lang/Object;")]
    [DataRow("[I", "java/util/List")]
    [DataRow("[Ljava/lang/String;", "java/util/List")]
    [DataRow("[I", "[Ljava/util/List;")]
    [DataRow("[[I", "[Ljava/util/List;")]
    [DataRow("[Ljava/lang/Object;", "[Ljava/lang/String;")]
    [DataRow("java/lang/String", "[Ljava/lang/String;")]
    [DataRow("does/not/Exist", "[Ljava/lang/String;")]
    [DataRow("java/lang/String", "[Ldoes/not/Exist;")]
    [DataRow("[Ldoes/not/Exist;", "java/lang/String")]
    [DataRow("[Ldoes/not/Exist;", "[I")]
    [DataRow("[I", "[Ldoes/not/Exist;")]
    [DataRow("[[Ldoes/not/Exist;", "[[I")]
    public void NotAssignable(string source, string target)
    {
        var (system, types) = Load(source, target);
        system.GetAssignability(types[0], types[1]).Should().Be(Assignability.NotAssignable);
    }

    /// <summary>
    /// What a value is at a merge point if it can be of either type (JVMS 4.10.2.2).
    /// </summary>
    /// <param name="first"></param>
    /// <param name="second"></param>
    /// <param name="expected">The name as the runtime has it.</param>
    [TestMethod]
    [DataRow("java/lang/String", "java/lang/String", "java.lang.String")]
    [DataRow("java/lang/Integer", "java/lang/Long", "java.lang.Number")]
    [DataRow("java/util/ArrayList", "java/util/LinkedList", "java.util.AbstractList")]
    [DataRow("java/util/ArrayList", "java/util/AbstractList", "java.util.AbstractList")]
    [DataRow("java/util/AbstractList", "java/util/ArrayList", "java.util.AbstractList")]
    [DataRow("java/lang/Object", "java/util/List", "java.lang.Object")]
    [DataRow("java/util/List", "java/util/ArrayList", "java.util.List")]
    [DataRow("java/util/ArrayList", "java/util/List", "java.util.List")]
    [DataRow("java/util/List", "java/lang/String", "java.lang.Object")]
    [DataRow("java/util/List", "java/util/Set", "java.lang.Object")]
    [DataRow("[Ljava/lang/Integer;", "[Ljava/lang/Long;", "[Ljava.lang.Number;")]
    [DataRow("[[Ljava/lang/Integer;", "[[Ljava/lang/Long;", "[[Ljava.lang.Number;")]
    [DataRow("[Ljava/lang/String;", "[[Ljava/lang/String;", "[Ljava.lang.Object;")]
    [DataRow("[[[Ljava/lang/String;", "[[Ljava/lang/String;", "[[Ljava.lang.Object;")]
    [DataRow("[I", "[J", "java.lang.Object")]
    [DataRow("[[I", "[[J", "[Ljava.lang.Object;")]
    [DataRow("[I", "[Ljava/lang/Object;", "java.lang.Object")]
    [DataRow("[[I", "[Ljava/lang/String;", "[Ljava.lang.Object;")]
    [DataRow("[Ljava/lang/String;", "java/lang/String", "java.lang.Object")]
    [DataRow("java/lang/Integer", "[I", "java.lang.Object")]
    [DataRow("does/not/Exist", "java/lang/String", "java.lang.Object")]
    [DataRow("java/lang/String", "[Ldoes/not/Exist;", "java.lang.Object")]
    [DataRow("[Ldoes/not/Exist;", "[I", "java.lang.Object")]
    [DataRow("[Ldoes/not/Exist;", "[Ljava/lang/String;", "[Ljava.lang.Object;")]
    public void CommonSuperclass(string first, string second, string expected)
    {
        var (system, types) = Load(first, second);
        system.GetCommonSuperclass(types[0], types[1]).Type.JavaType.Name.Should().Be(expected);
    }

    /// <summary>
    /// Only the interfaces that the class file of the class itself names.
    /// </summary>
    /// <param name="className"></param>
    /// <param name="interfaceName"></param>
    /// <param name="expected"></param>
    [TestMethod]
    [DataRow("java/util/ArrayList", "java/util/List", true)]
    [DataRow("java/util/ArrayList", "java/util/Collection", false)]
    [DataRow("java/util/ArrayList", "java/util/AbstractList", false)]
    [DataRow("does/not/Exist", "java/util/List", false)]
    public void DirectSuperinterface(string className, string interfaceName, bool expected)
    {
        var (system, types) = Load(className, interfaceName);
        system.IsDirectSuperinterface(types[0].Type, types[1].Type).Should().Be(expected);
    }

    /// <summary>
    /// The array instructions need to know what an array contains.
    /// </summary>
    [TestMethod]
    public void ComponentKinds()
    {
        var (system, types) = Load("[Z", "[B", "[C", "[S", "[I", "[J", "[F", "[D", "[Ljava/lang/String;", "[[I", "[Ldoes/not/Exist;", "java/lang/String");
        types.Select(type => system.GetComponentKind(type)).Should().Equal(
            ArrayComponentKind.Boolean, ArrayComponentKind.Byte, ArrayComponentKind.Char, ArrayComponentKind.Short,
            ArrayComponentKind.Int, ArrayComponentKind.Long, ArrayComponentKind.Float, ArrayComponentKind.Double,
            ArrayComponentKind.Reference, ArrayComponentKind.Reference, ArrayComponentKind.Reference, ArrayComponentKind.None);
    }

    /// <summary>
    /// The components of an array can be arrays, and their class doesn't have to exist.
    /// </summary>
    /// <param name="arrayName"></param>
    /// <param name="expected">The name as the runtime has it.</param>
    [TestMethod]
    [DataRow("[Ljava/lang/String;", "java.lang.String")]
    [DataRow("[[I", "[I")]
    [DataRow("[Ldoes/not/Exist;", "does.not.Exist")]
    [DataRow("[[Ldoes/not/Exist;", "[Ldoes.not.Exist;")]
    public void ComponentType(string arrayName, string expected)
    {
        var (system, types) = Load(arrayName);
        system.GetComponentType(types[0].Type).JavaType.Name.Should().Be(expected);
    }

    /// <summary>
    /// A class that can't be loaded has no type of its own, but it is still the same as itself.
    /// </summary>
    [TestMethod]
    public void ArrayOfClassThatCannotBeLoaded()
    {
        var (system, types) = Load("does/not/Exist", "[Ldoes/not/Exist;", "java/lang/String", "[Ljava/lang/String;");
        system.IsSameClass(system.GetArrayType(types[0].Type), types[1].Type).Should().BeTrue();
        system.IsSameClass(system.GetArrayType(types[2].Type), types[3].Type).Should().BeTrue();
        system.IsSameClass(types[0].Type, types[2].Type).Should().BeFalse();
    }

}
