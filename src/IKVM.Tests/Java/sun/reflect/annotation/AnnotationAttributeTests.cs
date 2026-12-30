using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

using FluentAssertions;

using IKVM.Attributes;
using IKVM.Java.Tests.Util;
using IKVM.Tests.Util;

using java.lang.annotation;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.sun.reflect.annotation;

/// <summary>
/// ikvmc makes a .NET attribute of each annotation type, so that .NET code finds the annotations of a class with
/// <see cref="MemberInfo.GetCustomAttributes(bool)"/>. Such attributes are equal if their type and their values are.
/// </summary>
[TestClass]
public class AnnotationAttributeTests
{

    /// <summary>
    /// The name of the class that the test classes are nested in.
    /// </summary>
    const string TestClassesName = "ikvm.tests.java.sun.reflect.annotation.AnnotationAttributeTestClasses";

    /// <summary>
    /// The test classes, compiled with ikvmc, or <c>null</c> if there is none for this platform.
    /// </summary>
    static Assembly testAssembly;

    /// <summary>
    /// Compiles the test classes with javac, and the result with ikvmc.
    /// </summary>
    /// <param name="context"></param>
    /// <returns></returns>
    [ClassInitialize]
    public static async Task ClassInitialize(TestContext context)
    {
        if (TestImporter.IsSupported == false)
            return;

        using var source = new StreamReader(typeof(AnnotationAttributeTests).Assembly.GetManifestResourceStream("IKVM.Tests.Java.sun.reflect.annotation.AnnotationAttributeTestClasses.java"));
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(TestClassesName, source.ReadToEnd())]);
        compiler.Compile();

        var directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n")));
        var jar = Path.Combine(directory.FullName, "AnnotationAttributeTestClasses.jar");
        compiler.WriteJar(jar);
        testAssembly = await TestImporter.ImportAsync(context, jar);
    }

    /// <summary>
    /// Gets a class that is nested in AnnotationAttributeTestClasses.
    /// </summary>
    /// <param name="name"></param>
    /// <returns></returns>
    static Type GetTestClass(string name)
    {
        if (testAssembly == null)
            Assert.Inconclusive("There is no ikvmc for this platform.");

        return testAssembly.GetType(TestClassesName + "+" + name, true);
    }

    /// <summary>
    /// Gets the attribute that .NET code finds on a test class. It is a new object each time.
    /// </summary>
    /// <param name="annotationType">The simple name of the annotation type.</param>
    /// <param name="className"></param>
    /// <returns></returns>
    static Attribute GetAttribute(string annotationType, string className)
    {
        return (Attribute)GetTestClass(className).GetCustomAttributes(false).OfType<Annotation>().Single(i => i.annotationType().getSimpleName() == annotationType);
    }

    /// <summary>
    /// Gets the annotation that Java code finds on a test class. It isn't an attribute, but a proxy, as in other Java runtimes.
    /// </summary>
    /// <param name="annotationType">The simple name of the annotation type.</param>
    /// <param name="className"></param>
    /// <returns></returns>
    static Annotation GetAnnotation(string annotationType, string className)
    {
        return ((global::java.lang.Class)GetTestClass(className)).getAnnotations().Single(i => i.annotationType().getSimpleName() == annotationType);
    }

    /// <summary>
    /// An attribute equals itself and any other one with the same values.
    /// </summary>
    /// <param name="annotationType"></param>
    [TestMethod]
    [DataRow("Plain")]
    [DataRow("WithLambda")]
    [DataRow("NotPublic")]
    [DataRow("WithHiddenType")]
    [DataRow("Entries")]
    public void EqualsAttributeWithSameValues(string annotationType)
    {
        var attribute = GetAttribute(annotationType, "First");
        attribute.Equals(attribute).Should().BeTrue();

        var same = GetAttribute(annotationType, "Same");
        same.Should().NotBeSameAs(attribute);
        attribute.Equals(same).Should().BeTrue();
        attribute.GetHashCode().Should().Be(same.GetHashCode());

        attribute.Equals(GetAttribute(annotationType, "Other")).Should().BeFalse();
    }

    /// <summary>
    /// An attribute equals the annotation that Java reflection returns, if that has the same values.
    /// </summary>
    /// <param name="annotationType"></param>
    [TestMethod]
    [DataRow("Plain")]
    [DataRow("WithLambda")]
    [DataRow("NotPublic")]
    [DataRow("WithHiddenType")]
    [DataRow("Entries")]
    public void EqualsAnnotationWithSameValues(string annotationType)
    {
        var attribute = GetAttribute(annotationType, "First");
        GetAnnotation(annotationType, "Same").Should().NotBeAssignableTo<Attribute>();
        attribute.Equals(GetAnnotation(annotationType, "First")).Should().BeTrue();
        attribute.Equals(GetAnnotation(annotationType, "Same")).Should().BeTrue();
        attribute.Equals(GetAnnotation(annotationType, "Other")).Should().BeFalse();
    }

    /// <summary>
    /// An attribute equals an object of a class that implements the annotation type, if that has the same values.
    /// </summary>
    [TestMethod]
    public void EqualsImplementationWithSameValues()
    {
        var attribute = GetAttribute("NotPublic", "First");
        attribute.Equals(Activator.CreateInstance(GetTestClass("NotPublicImplementation"), "default")).Should().BeTrue();
        attribute.Equals(Activator.CreateInstance(GetTestClass("NotPublicImplementation"), "other")).Should().BeFalse();
    }

    /// <summary>
    /// One member with another value makes a difference, no matter which, and also if it is one of an annotation within the
    /// annotation.
    /// </summary>
    /// <param name="annotationType"></param>
    [TestMethod]
    [DataRow("Pair")]
    [DataRow("WithPair")]
    public void ComparesEveryMember(string annotationType)
    {
        var attribute = GetAttribute(annotationType, "First");
        attribute.Equals(GetAttribute(annotationType, "Same")).Should().BeTrue();
        attribute.Equals(GetAttribute(annotationType, "OtherFirst")).Should().BeFalse();
        attribute.Equals(GetAttribute(annotationType, "OtherSecond")).Should().BeFalse();
    }

    /// <summary>
    /// Attributes with arrays of a different length aren't equal, even if one starts with the values of the other.
    /// </summary>
    [TestMethod]
    public void ComparesLengthOfArrays()
    {
        var attribute = GetAttribute("Entries", "First");
        var more = GetAttribute("Entries", "MoreEntries");
        attribute.Equals(more).Should().BeFalse();
        more.Equals(attribute).Should().BeFalse();
    }

    /// <summary>
    /// An attribute can lack a value, for example if its annotation type got another member after the class was compiled. Then
    /// it only equals itself.
    /// </summary>
    [TestMethod]
    public void EqualsOnlyItselfWithoutValue()
    {
        // the constructor that doesn't take the value isn't public
        var attribute = Activator.CreateInstance(GetTestClass("EntryAttribute"), true);
        attribute.Equals(attribute).Should().BeTrue();
        attribute.Equals(Activator.CreateInstance(GetTestClass("EntryAttribute"), true)).Should().BeFalse();
        attribute.Equals(Activator.CreateInstance(GetTestClass("EntryAttribute"), "1")).Should().BeFalse();
    }

    /// <summary>
    /// The value of an attribute can be one that can't be read any more, for example an enum constant that is gone. Such an
    /// attribute doesn't equal another one. The comparison doesn't fail, no matter which of the two is asked.
    /// </summary>
    [TestMethod]
    public void DoesNotEqualAttributeWithUnreadableValue()
    {
        const string Prefix = "Likvm/tests/java/sun/reflect/annotation/AnnotationAttributeTestClasses$";

        // an attribute decodes its values when it is asked for one the first time, so each comparison takes a new one
        Attribute CreateUnreadable() => (Attribute)GetTestClass("WithHiddenTypeAttribute").GetConstructor([typeof(object[])]).Invoke([new object[]
        {
            AnnotationDefaultAttribute.TAG_ANNOTATION, Prefix + "WithHiddenType;",
            "value", new object[] { AnnotationDefaultAttribute.TAG_ENUM, Prefix + "Color;", "BLUE" },
        }]);

        var attribute = GetAttribute("WithHiddenType", "First");
        attribute.Equals(CreateUnreadable()).Should().BeFalse();
        CreateUnreadable().Equals(attribute).Should().BeFalse();
        CreateUnreadable().Equals(CreateUnreadable()).Should().BeFalse();
    }

    /// <summary>
    /// An attribute doesn't equal one of another type, although the values are the same.
    /// </summary>
    [TestMethod]
    public void DoesNotEqualOtherType()
    {
        var attribute = GetAttribute("Plain", "First");
        attribute.Equals(GetAttribute("NotPublic", "First")).Should().BeFalse();
        attribute.Equals(GetAnnotation("NotPublic", "First")).Should().BeFalse();
        attribute.Equals("default").Should().BeFalse();
        attribute.Equals(null).Should().BeFalse();
    }

}
