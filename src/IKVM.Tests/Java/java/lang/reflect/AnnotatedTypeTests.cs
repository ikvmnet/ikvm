using System.Linq;

using FluentAssertions;

using IKVM.ByteCode;
using IKVM.Java.Tests.Util;
using IKVM.Tests.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using AnnotatedType = java.lang.reflect.AnnotatedType;

namespace IKVM.Tests.Java.java.lang.reflect;

/// <summary>
/// Reflection can return a type together with its annotations, for example with <c>Method.getAnnotatedReturnType</c>. These
/// tests ask classes that have no annotations. The answer is the type alone.
/// </summary>
/// <remarks>
/// The classes have no generic signatures and no names of parameters either, so the runtime keeps no metadata for them.
/// <c>TypeAnnotationTests</c> asks classes with annotations.
/// </remarks>
[TestClass]
public class AnnotatedTypeTests
{

    /// <summary>
    /// Name of the Java class.
    /// </summary>
    const string ClassName = "AnnotatedTypeTest";

    /// <summary>
    /// Source of the Java class.
    /// </summary>
    const string ClassSource = """
        import java.io.IOException;

        public class AnnotatedTypeTest extends Thread implements Runnable, Cloneable {

            public long field;

            public AnnotatedTypeTest(String name, int[] numbers) throws IOException {
            }

            public String method(int number, Object[] objects) throws IOException, InterruptedException {
                return null;
            }

        }
        """;

    /// <summary>
    /// Name of the Java interface.
    /// </summary>
    const string InterfaceName = "AnnotatedTypeTestInterface";

    /// <summary>
    /// Source of the Java interface.
    /// </summary>
    const string InterfaceSource = """
        public interface AnnotatedTypeTestInterface extends Runnable, Cloneable {

            Object method(String text);

        }
        """;

    /// <summary>
    /// Holds the class files.
    /// </summary>
    static InMemoryCompiler compiler;

    /// <summary>
    /// Compiles the Java source.
    /// </summary>
    /// <param name="context"></param>
    [ClassInitialize]
    public static void ClassInitialize(TestContext context)
    {
        compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, ClassSource), new InMemoryCodeUnit(InterfaceName, InterfaceSource)]);
        compiler.Compile();
    }

    /// <summary>
    /// Loads a class with a class loader of its own, so that the test is the first to use it.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    static global::java.lang.Class Load(string name) => new ByteArrayClassLoader().Define(name, compiler.GetClassBytes(name));

    /// <summary>
    /// Loads a class and gets the method named <c>method</c>.
    /// </summary>
    /// <param name="className"></param>
    /// <returns></returns>
    static global::java.lang.reflect.Method LoadMethod(string className) => Load(className).getDeclaredMethods().Single(i => i.getName() == "method");

    /// <summary>
    /// Checks the names of the types, and that none of the types has an annotation.
    /// </summary>
    /// <param name="types"></param>
    /// <param name="names"></param>
    static void ShouldOnlyBeTypes(AnnotatedType[] types, params string[] names)
    {
        types.Select(i => i.getType().getTypeName()).Should().Equal(names);
        types.SelectMany(i => i.getAnnotations()).Should().BeEmpty();
    }

    /// <summary>
    /// Checks the superclass of a class.
    /// </summary>
    [TestMethod]
    public void ClassReturnsSuperclass()
    {
        ShouldOnlyBeTypes([Load(ClassName).getAnnotatedSuperclass()], "java.lang.Thread");
    }

    /// <summary>
    /// Checks the interfaces of a class.
    /// </summary>
    [TestMethod]
    public void ClassReturnsInterfaces()
    {
        ShouldOnlyBeTypes(Load(ClassName).getAnnotatedInterfaces(), "java.lang.Runnable", "java.lang.Cloneable");
    }

    /// <summary>
    /// Checks the return type of a method.
    /// </summary>
    [TestMethod]
    public void MethodReturnsReturnType()
    {
        ShouldOnlyBeTypes([LoadMethod(ClassName).getAnnotatedReturnType()], "java.lang.String");
    }

    /// <summary>
    /// Checks the type of <c>this</c> in a method.
    /// </summary>
    [TestMethod]
    public void MethodReturnsReceiverType()
    {
        ShouldOnlyBeTypes([LoadMethod(ClassName).getAnnotatedReceiverType()], ClassName);
    }

    /// <summary>
    /// Checks the parameter types of a method.
    /// </summary>
    [TestMethod]
    public void MethodReturnsParameterTypes()
    {
        ShouldOnlyBeTypes(LoadMethod(ClassName).getAnnotatedParameterTypes(), "int", "java.lang.Object[]");
    }

    /// <summary>
    /// Checks the exceptions that a method declares.
    /// </summary>
    [TestMethod]
    public void MethodReturnsExceptionTypes()
    {
        ShouldOnlyBeTypes(LoadMethod(ClassName).getAnnotatedExceptionTypes(), "java.io.IOException", "java.lang.InterruptedException");
    }

    /// <summary>
    /// Checks all types of a constructor.
    /// </summary>
    [TestMethod]
    public void ConstructorReturnsTypes()
    {
        var constructor = Load(ClassName).getDeclaredConstructors().Single();
        ShouldOnlyBeTypes([constructor.getAnnotatedReturnType()], ClassName);
        ShouldOnlyBeTypes([constructor.getAnnotatedReceiverType()], ClassName);
        ShouldOnlyBeTypes(constructor.getAnnotatedParameterTypes(), "java.lang.String", "int[]");
        ShouldOnlyBeTypes(constructor.getAnnotatedExceptionTypes(), "java.io.IOException");
    }

    /// <summary>
    /// Checks the type of a field.
    /// </summary>
    [TestMethod]
    public void FieldReturnsType()
    {
        ShouldOnlyBeTypes([Load(ClassName).getDeclaredField("field").getAnnotatedType()], "long");
    }

    /// <summary>
    /// Checks the types of an interface and of its method.
    /// </summary>
    [TestMethod]
    public void InterfaceReturnsTypes()
    {
        ShouldOnlyBeTypes(Load(InterfaceName).getAnnotatedInterfaces(), "java.lang.Runnable", "java.lang.Cloneable");
        ShouldOnlyBeTypes([LoadMethod(InterfaceName).getAnnotatedReturnType()], "java.lang.Object");
        ShouldOnlyBeTypes(LoadMethod(InterfaceName).getAnnotatedParameterTypes(), "java.lang.String");
    }

    /// <summary>
    /// Checks a class file from before Java 5, which can't have annotations.
    /// </summary>
    [TestMethod]
    public void OldClassFileReturnsTypes()
    {
        var builder = new TestClassBuilder("AnnotatedTypeOldTest", AccessFlag.Public, 48, "java/lang/Cloneable");
        var c = new ByteArrayClassLoader().Define(builder.Name, builder.ToArray());
        ShouldOnlyBeTypes([c.getAnnotatedSuperclass()], "java.lang.Object");
        ShouldOnlyBeTypes(c.getAnnotatedInterfaces(), "java.lang.Cloneable");
        ShouldOnlyBeTypes(c.getDeclaredMethods().Single(i => i.getName() == "h").getAnnotatedParameterTypes(), "java.lang.Throwable");
    }

}
