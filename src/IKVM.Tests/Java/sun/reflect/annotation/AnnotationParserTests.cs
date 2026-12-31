using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;

using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Tests.Util;

using java.lang.annotation;
using java.lang.reflect;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.sun.reflect.annotation;

/// <summary>
/// Reflection reads annotations with OpenJDK's <c>AnnotationParser</c>, which needs them in the format of the class file. IKVM
/// has them in another form, as .NET attributes or as decoded values, and converts them back.
/// </summary>
[TestClass]
public class AnnotationParserTests
{

    /// <summary>
    /// The package of the test classes, with a dot at the end.
    /// </summary>
    const string Package = "ikvm.tests.java.sun.reflect.annotation.";

    /// <summary>
    /// The name of the class that the test classes are nested in.
    /// </summary>
    const string TestClassesName = Package + "AnnotationParserTestClasses";

    /// <summary>
    /// The elements of the annotation type Values, with the default value of each and the value that it has on OtherValues.
    /// </summary>
    static readonly (string Name, string DefaultValue, string OtherValue)[] Elements =
    [
        ("booleanValue", "true", "false"),
        ("byteValue", "-128", "127"),
        ("charValue", "\uffff", "\0"),
        ("shortValue", "-32768", "32767"),
        ("intValue", "-2147483648", "2147483647"),
        ("longValue", "-9223372036854775808", "9223372036854775807"),
        ("floatValue", "NaN", "1.4E-45"),
        ("doubleValue", "-0.0", "1.7976931348623157E308"),
        ("stringValue", "", "\0 \ud83d\ude00 \ud800 \udc00"),
        ("classValue", "interface java.util.Map$Entry", "class [LColor;"),
        ("enumValue", "GREEN", "RED"),
        ("annotationValue", "@Text(value=default)", "@Text(value=other)"),
        ("booleanArray", "[true, false]", "[]"),
        ("byteArray", "[-1, 0, 1]", "[]"),
        ("charArray", "[a, b]", "[]"),
        ("shortArray", "[-1, 0, 1]", "[]"),
        ("intArray", "[-1, 0, 1]", "[]"),
        ("longArray", "[-1, 0, 1]", "[]"),
        ("floatArray", "[0.0, -0.0, -Infinity]", "[]"),
        ("doubleArray", "[0.0, -0.0, Infinity]", "[]"),
        ("stringArray", "[a, b]", "[]"),
        ("classArray", "[void, int, class [[J, class [Ljava.util.Map$Entry;, class Color]", "[]"),
        ("enumArray", "[RED, GREEN]", "[]"),
        ("annotationArray", "[@Text(value=1), @Text(value=2)]", "[]"),
    ];

    /// <summary>
    /// The test classes, compiled with javac.
    /// </summary>
    static InMemoryCompiler testClasses;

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
        using var source = new StreamReader(typeof(AnnotationParserTests).Assembly.GetManifestResourceStream("IKVM.Tests.Java.sun.reflect.annotation.AnnotationParserTestClasses.java"));
        testClasses = Compile((TestClassesName, source.ReadToEnd()));

        if (TestImporter.IsSupported)
        {
            var jar = Path.Combine(CreateDirectory(), "AnnotationParserTestClasses.jar");
            testClasses.WriteJar(jar);
            testAssembly = await TestImporter.ImportAsync(context, jar);
        }
    }

    /// <summary>
    /// Gets or sets the context of the current test.
    /// </summary>
    public TestContext TestContext { get; set; }

    /// <summary>
    /// Compiles Java source files, given by the name of their class and their text.
    /// </summary>
    /// <param name="sources"></param>
    /// <returns></returns>
    static InMemoryCompiler Compile(params (string Name, string Code)[] sources)
    {
        var compiler = new InMemoryCompiler(sources.Select(i => new InMemoryCodeUnit(i.Name, i.Code)).ToArray());
        compiler.Compile();
        return compiler;
    }

    /// <summary>
    /// Creates a new folder for files of a test.
    /// </summary>
    /// <returns></returns>
    static string CreateDirectory()
    {
        return Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("n"))).FullName;
    }

    /// <summary>
    /// Gets a class that is nested in AnnotationParserTestClasses. Those of a class loader are new each time.
    /// </summary>
    /// <param name="origin"></param>
    /// <param name="name"></param>
    /// <returns></returns>
    static global::java.lang.Class GetClass(ClassOrigin origin, string name)
    {
        if (origin == ClassOrigin.ClassLoader)
            return new CompiledClassLoader(testClasses).loadClass($"{TestClassesName}${name}");

        SkipWithoutImporter();
        return (global::java.lang.Class)testAssembly.GetType($"{TestClassesName}+{name}", true);
    }

    /// <summary>
    /// Ends the test if there is no ikvmc for this platform.
    /// </summary>
    static void SkipWithoutImporter()
    {
        if (TestImporter.IsSupported == false)
            Assert.Inconclusive("There is no ikvmc for this platform.");
    }

    /// <summary>
    /// Describes a value of an annotation, or annotations, as Java prints them but without the names of the packages.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    static string Describe(object value)
    {
        // Java can print arrays of any type if they are within another one
        var text = global::java.util.Arrays.deepToString([value]);
        return text.Substring(1, text.Length - 2).Replace(TestClassesName + "$", "").Replace(Package, "");
    }

    /// <summary>
    /// Describes the values of an annotation of the type Values.
    /// </summary>
    /// <param name="annotation"></param>
    /// <returns></returns>
    static string[] DescribeElements(Annotation annotation)
    {
        return Elements.Select(i => $"{i.Name} = {Describe(annotation.annotationType().getMethod(i.Name).invoke(annotation))}").ToArray();
    }

    /// <summary>
    /// Values of every type can be read.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void ReadsEveryKindOfValue(ClassOrigin origin)
    {
        DescribeElements(GetClass(origin, "OtherValues").getAnnotations().Single()).Should().Equal(Elements.Select(i => $"{i.Name} = {i.OtherValue}"));
    }

    /// <summary>
    /// An annotation has the default values of its type if it doesn't have others.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void ReadsEveryKindOfDefaultValue(ClassOrigin origin)
    {
        var annotation = GetClass(origin, "DefaultValues").getAnnotations().Single();
        DescribeElements(annotation).Should().Equal(Elements.Select(i => $"{i.Name} = {i.DefaultValue}"));
        Elements.Select(i => Describe(annotation.annotationType().getMethod(i.Name).getDefaultValue())).Should().Equal(Elements.Select(i => i.DefaultValue));
    }

    /// <summary>
    /// The members of a class have annotations of their own, and so have their parameters.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void ReadsAnnotationsOfMembers(ClassOrigin origin)
    {
        var members = GetClass(origin, "Members");
        Describe(members.getAnnotations()).Should().Be("[@Text(value=class)]");
        Describe(members.getField("field").getAnnotations()).Should().Be("[@Text(value=field)]");
        Describe(members.getField("CONSTANT").getAnnotations()).Should().Be("[@Text(value=static field)]");
        members.getField("withoutAnnotation").getAnnotations().Should().BeEmpty();

        global::java.lang.Class[] parameterTypes = [global::java.lang.Integer.TYPE, global::java.lang.Integer.TYPE, typeof(global::java.lang.String)];
        foreach (var (executable, text) in new (Executable, string)[]
        {
            (members.getConstructor(parameterTypes), "constructor"),
            (members.getMethod("method", parameterTypes), "method"),
            (members.getMethod("staticMethod", parameterTypes), "static method"),
        })
        {
            Describe(executable.getAnnotations()).Should().Be($"[@Text(value={text})]");

            var parameters = executable.getParameterAnnotations();
            parameters.Select(i => i.Length).Should().Equal(1, 0, 2);
            Describe(parameters[0]).Should().Be("[@Text(value=first)]");
            parameters[2].Select(i => i.annotationType().getSimpleName()).Should().BeEquivalentTo("Text", "Values");
            DescribeElements(parameters[2].Single(i => i.annotationType().getSimpleName() == "Values")).Should().Contain("intValue = 3").And.Contain("longValue = -9223372036854775808");
        }

        var method = members.getMethod("withoutAnnotation", global::java.lang.Integer.TYPE, global::java.lang.Integer.TYPE);
        method.getAnnotations().Should().BeEmpty();
        method.getDefaultValue().Should().BeNull();
        method.getParameterAnnotations().Select(i => i.Length).Should().Equal(0, 0);
    }

    /// <summary>
    /// An abstract class doesn't have to declare the methods of its interfaces. The runtime adds them, behind those of the class
    /// file, and they have no annotations even if others do.
    /// </summary>
    [TestMethod]
    public void AddedMethodHasNoAnnotations()
    {
        var loader = new CompiledClassLoader(Compile(("AbstractRunnable", "public abstract class AbstractRunnable implements Runnable { @Deprecated public void method(@Deprecated int parameter) { } }")));
        var methods = global::IKVM.Runtime.RuntimeJavaType.FromClass(loader.loadClass("AbstractRunnable")).GetMethods().ToDictionary(i => i.Name, i => i.ToMethodOrConstructor(false));

        methods["method"].getAnnotations().Should().HaveCount(1);
        methods["run"].getAnnotations().Should().BeEmpty();
    }

    /// <summary>
    /// The annotations on types are kept in the format of the class file, with their constants. The others share the constant pool
    /// with them, no matter which are read first.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void ReadsTypeAnnotationsNextToOthers(ClassOrigin origin)
    {
        var c = GetClass(origin, "WithTypeAnnotations");
        var typeOfField = () => c.getField("field").getAnnotatedType();
        var typeOfMethod = () => c.getMethod("method").getAnnotatedReturnType();

        string[] DescribeArguments(AnnotatedType type) => ((AnnotatedParameterizedType)type).getAnnotatedActualTypeArguments().Select(i => Describe(i.getAnnotations())).ToArray();

        for (int i = 0; i < 2; i++)
        {
            Describe(c.getAnnotatedSuperclass().getAnnotations()).Should().Match("[@TypeText(*)]").And.Contain("value=superclass").And.Contain("number=1");
            Describe(c.getAnnotations()).Should().Be("[@Text(value=class)]");
            Describe(c.getField("field").getAnnotations()).Should().Be("[@Text(value=field)]");
            DescribeArguments(typeOfField()).Should().SatisfyRespectively(
                key => key.Should().Contain("value=key").And.Contain("number=2"),
                value => value.Should().Contain("value=value").And.Contain("number=3"));
            var annotations = c.getMethod("method").getAnnotations().ToDictionary(i => i.annotationType().getSimpleName());
            annotations.Keys.Should().BeEquivalentTo("Text", "Values");
            Describe(annotations["Text"]).Should().Be("@Text(value=method)");
            DescribeElements(annotations["Values"]).Should().Contain($"intArray = [{string.Join(", ", Enumerable.Range(1, 40))}]");
            DescribeArguments(typeOfMethod()).Should().SatisfyRespectively(
                key => key.Should().Contain("value=key").And.Contain("number=4"),
                value => value.Should().Contain("value=value").And.Contain("number=5"));
        }
    }

    /// <summary>
    /// If the enum constant of a value is gone, only reading this value fails, and not that of the other annotations.
    /// </summary>
    /// <param name="origin"></param>
    /// <returns></returns>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public async Task FailsOnlyForValueThatIsGone(ClassOrigin origin)
    {
        var before = Compile(
            ("Color", "public enum Color { RED, GREEN }"),
            ("Colored", "import java.lang.annotation.*; @Retention(RetentionPolicy.RUNTIME) public @interface Colored { Color value(); int number(); }"),
            ("Numbered", "import java.lang.annotation.*; @Retention(RetentionPolicy.RUNTIME) public @interface Numbered { int value(); }"),
            ("ColoredUser", "@Colored(value = Color.RED, number = 1) @Numbered(2) public class ColoredUser { }"));
        var after = Compile(("Color", "public enum Color { GREEN }"));

        byte[] GetClassBytes(string name) => (name == "Color" ? after : before).GetClassBytes(name);
        string[] names = ["Color", "Colored", "Numbered", "ColoredUser"];

        global::java.lang.Class user = null;
        if (origin == ClassOrigin.ClassLoader)
        {
            var loader = new Runtime.ByteArrayClassLoader();
            foreach (var name in names)
                user = loader.Define(name, GetClassBytes(name));
        }
        else
        {
            SkipWithoutImporter();
            var jar = Path.Combine(CreateDirectory(), "ValueThatIsGone.jar");
            WriteJar(jar, names.Select(i => (i, GetClassBytes(i))).ToArray());
            user = (global::java.lang.Class)(await TestImporter.ImportAsync(TestContext, jar)).GetType("ColoredUser", true);
        }

        var annotations = user.getAnnotations().ToDictionary(i => i.annotationType().getName());
        annotations.Keys.Should().BeEquivalentTo("Colored", "Numbered");

        object GetValue(string annotation, string element) => annotations[annotation].annotationType().getMethod(element).invoke(annotations[annotation]);
        Describe(GetValue("Numbered", "value")).Should().Be("2");
        Describe(GetValue("Colored", "number")).Should().Be("1");
        new Action(() => GetValue("Colored", "value")).Should().Throw<InvocationTargetException>().Which.getCause().Should().BeOfType<global::java.lang.EnumConstantNotPresentException>();
    }

    /// <summary>
    /// Writes classes to a JAR.
    /// </summary>
    /// <param name="path"></param>
    /// <param name="classes"></param>
    static void WriteJar(string path, params (string Name, byte[] Bytes)[] classes)
    {
        var jar = new global::java.util.jar.JarOutputStream(new global::java.io.FileOutputStream(path));
        foreach (var (name, bytes) in classes)
        {
            jar.putNextEntry(new global::java.util.jar.JarEntry(name.Replace('.', '/') + ".class"));
            jar.write(bytes);
            jar.closeEntry();
        }

        jar.close();
    }

    /// <summary>
    /// A class written in C#. Its compiler sets the elements of an annotation one by one.
    /// </summary>
    [global::javax.xml.bind.annotation.XmlAccessorType(global::javax.xml.bind.annotation.XmlAccessType.__Enum.FIELD)]
    [global::javax.xml.bind.annotation.XmlRootElement(name = "order", @namespace = null)]
    [global::javax.xml.bind.annotation.XmlType(propOrder = ["Id", "Name"], factoryClass = typeof(global::java.util.ArrayList))]
    public class WrittenInCSharp
    {

        [global::javax.xml.bind.annotation.XmlElement(required = true, type = typeof(int[]))]
        public int Id;

        [global::java.lang.Deprecated]
        public string Name([global::javax.jws.WebParam(mode = global::javax.jws.WebParam.Mode.__Enum.OUT)] int id, int other) => null;

    }

    /// <summary>
    /// A class written in C# can have Java annotations. One that is set to <c>null</c>, which Java doesn't have, keeps its default.
    /// </summary>
    [TestMethod]
    public void ReadsAnnotationsWrittenInCSharp()
    {
        global::java.lang.Class c = typeof(WrittenInCSharp);

        string GetValue(Annotation annotation, string element) => Describe(annotation.annotationType().getMethod(element).invoke(annotation));

        c.getAnnotations().Should().HaveCount(3);
        GetValue(c.getAnnotation(typeof(global::javax.xml.bind.annotation.XmlAccessorType)), "value").Should().Be("FIELD");
        GetValue(c.getAnnotation(typeof(global::javax.xml.bind.annotation.XmlRootElement)), "name").Should().Be("order");
        GetValue(c.getAnnotation(typeof(global::javax.xml.bind.annotation.XmlRootElement)), "namespace").Should().Be("##default");
        GetValue(c.getAnnotation(typeof(global::javax.xml.bind.annotation.XmlType)), "propOrder").Should().Be("[Id, Name]");
        GetValue(c.getAnnotation(typeof(global::javax.xml.bind.annotation.XmlType)), "factoryClass").Should().Be("class java.util.ArrayList");

        var element = c.getField("Id").getAnnotations().Single();
        GetValue(element, "required").Should().Be("true");
        GetValue(element, "type").Should().Be("class [I");

        var method = c.getDeclaredMethods().Single(i => i.getName() == "Name");
        method.getAnnotations().Single().annotationType().Should().BeSameAs((global::java.lang.Class)typeof(global::java.lang.Deprecated));
        method.getParameterAnnotations().Select(i => i.Length).Should().Equal(1, 0);
        GetValue(method.getParameterAnnotations()[0][0], "mode").Should().Be("OUT");
    }

    /// <summary>
    /// The annotation type of a .NET attribute says where the attribute can be applied, and whether more than once.
    /// </summary>
    /// <param name="attribute"></param>
    /// <param name="annotations"></param>
    [TestMethod]
    [DataRow("cli.System.Diagnostics.ConditionalAttribute", "[@java.lang.annotation.Retention(value=RUNTIME), @java.lang.annotation.Target(value=[TYPE, METHOD]), @java.lang.annotation.Repeatable(value=interface cli.System.Diagnostics.ConditionalAttribute$Annotation$__Multiple)]")]
    [DataRow("cli.System.ThreadStaticAttribute", "[@java.lang.annotation.Retention(value=RUNTIME), @java.lang.annotation.Target(value=[FIELD])]")]
    public void AttributeHasAnnotations(string attribute, string annotations)
    {
        Describe(global::java.lang.Class.forName(attribute + "$Annotation").getAnnotations()).Should().Be(annotations);
    }

    /// <summary>
    /// The properties of a .NET attribute are optional, so the elements of its annotation type have default values.
    /// </summary>
    /// <param name="element"></param>
    /// <param name="defaultValue"></param>
    [TestMethod]
    [DataRow("ArraySubType", "__unspecified")]
    [DataRow("MarshalType", "")]
    [DataRow("MarshalTypeRef", "interface ikvm.internal.__unspecified")]
    [DataRow("SizeConst", "0")]
    [DataRow("SizeParamIndex", "0")]
    [DataRow("value", "null")]
    public void AttributeHasDefaultValues(string element, string defaultValue)
    {
        var type = global::java.lang.Class.forName("cli.System.Runtime.InteropServices.MarshalAsAttribute$Annotation");
        Describe(type.getMethod(element).getDefaultValue()).Should().Be(defaultValue);
    }

    /// <summary>
    /// The types of annotations and of their values are found although they are in an assembly that .NET doesn't find by its name,
    /// here because a program has loaded it from a folder for plug-ins.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task FindsTypesOfPlugIn()
    {
        SkipWithoutImporter();

        const string AnnotationName = Package + "PlugInAnnotation";
        const string UserName = Package + "PlugInUser";
        var classes = Compile(
            (AnnotationName, """
                package ikvm.tests.java.sun.reflect.annotation;

                import java.lang.annotation.*;

                @Retention(RetentionPolicy.RUNTIME)
                public @interface PlugInAnnotation {

                    enum Color { RED, GREEN }

                    String text();

                    Color color() default Color.GREEN;

                    Class<?>[] classes() default { };

                }
                """),
            (UserName, """
                package ikvm.tests.java.sun.reflect.annotation;

                @PlugInAnnotation(text = "class", color = PlugInAnnotation.Color.RED, classes = { PlugInAnnotation.Color.class, PlugInUser.class, String.class })
                public class PlugInUser {

                    @PlugInAnnotation(text = "method")
                    public void method(@PlugInAnnotation(text = "parameter") int parameter) {

                    }

                }
                """));

        var directory = CreateDirectory();
        var annotationJar = Path.Combine(directory, "PlugInAnnotation.jar");
        WriteJar(annotationJar, new[] { AnnotationName, AnnotationName + "$Color" }.Select(i => (i, classes.GetClassBytes(i))).ToArray());
        var annotationAssembly = await TestImporter.CompileAsync(TestContext, annotationJar);

        var userJar = Path.Combine(directory, "PlugInUser.jar");
        WriteJar(userJar, (UserName, classes.GetClassBytes(UserName)));
        var userAssembly = await TestImporter.CompileAsync(TestContext, userJar, null, annotationAssembly);

        global::java.lang.Class user = LoadPlugIn(userAssembly).GetType(UserName, true);
        Describe(user.getAnnotations().Single()).Should()
            .Contain("text=class").And
            .Contain("color=RED").And
            .Contain("classes=[class PlugInAnnotation$Color, class PlugInUser, class java.lang.String]");

        var method = user.getDeclaredMethods().Single();
        Describe(method.getAnnotations().Single()).Should().Contain("text=method").And.Contain("color=GREEN");
        Describe(method.getParameterAnnotations()[0].Single()).Should().Contain("text=parameter");
    }

    /// <summary>
    /// If a class that an annotation names is missing, or can't be loaded, only reading this value fails.
    /// </summary>
    /// <param name="missing">The class whose assembly is missing.</param>
    /// <returns></returns>
    [TestMethod]
    [DataRow("Named")]
    [DataRow("BaseOfNamed")]
    public async Task FailsOnlyForClassThatIsMissing(string missing)
    {
        SkipWithoutImporter();

        var classes = Compile(
            ("BaseOfNamed", "public class BaseOfNamed { }"),
            ("Named", "public class Named extends BaseOfNamed { }"),
            ("Naming", "import java.lang.annotation.*; @Retention(RetentionPolicy.RUNTIME) public @interface Naming { Class<?> value(); int number(); }"),
            ("NamingUser", "@Naming(value = Named.class, number = 1) @Deprecated public class NamingUser { }"));

        // each class is in an assembly of its own, except for the annotation type and its user
        var directory = CreateDirectory();
        var references = new List<string>();
        foreach (var names in new string[][] { ["BaseOfNamed"], ["Named"], ["NamingUser", "Naming"] })
        {
            var jar = Path.Combine(directory, names[0] + ".jar");
            WriteJar(jar, names.Select(i => (i, classes.GetClassBytes(i))).ToArray());
            references.Add(await TestImporter.CompileAsync(TestContext, jar, null, references.ToArray()));
        }

        File.Delete(Path.Combine(directory, missing + ".dll"));

        global::java.lang.Class user = LoadPlugIn(references.Last()).GetType("NamingUser", true);
        var annotations = user.getAnnotations().ToDictionary(i => i.annotationType().getName());
        annotations.Keys.Should().BeEquivalentTo("Naming", "java.lang.Deprecated");

        var type = annotations["Naming"].annotationType();
        type.getMethod("number").invoke(annotations["Naming"]).Should().Be(global::java.lang.Integer.valueOf(1));
        new Action(() => type.getMethod("value").invoke(annotations["Naming"])).Should().Throw<InvocationTargetException>()
            .Which.getCause().Should().BeOfType<global::java.lang.TypeNotPresentException>().Which.typeName().Should().Be("Named");
    }

    /// <summary>
    /// If the type of an annotation is missing, Java ignores the annotation. .NET can't read any attribute of the parameter then,
    /// which isn't a reason to fail either.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task IgnoresAnnotationOfMissingType()
    {
        SkipWithoutImporter();

        var classes = Compile(
            ("Missing", "import java.lang.annotation.*; @Retention(RetentionPolicy.RUNTIME) public @interface Missing { }"),
            ("MissingUser", "public class MissingUser { public void method(@Missing int first, @Deprecated int second) { } }"));

        var missingJar = Path.Combine(CreateDirectory(), "Missing.jar");
        WriteJar(missingJar, ("Missing", classes.GetClassBytes("Missing")));
        var missingAssembly = await TestImporter.CompileAsync(TestContext, missingJar);

        // the other assembly is in a folder of its own, so it won't find this one
        var userJar = Path.Combine(CreateDirectory(), "MissingUser.jar");
        WriteJar(userJar, ("MissingUser", classes.GetClassBytes("MissingUser")));
        var userAssembly = await TestImporter.CompileAsync(TestContext, userJar, null, missingAssembly);

        global::java.lang.Class user = LoadPlugIn(userAssembly).GetType("MissingUser", true);
        Describe(user.getDeclaredMethods().Single().getParameterAnnotations()).Should().Be("[[], [@java.lang.Deprecated()]]");
    }

    /// <summary>
    /// Loads an assembly in such a way that it finds other assemblies in its folder, but the runtime doesn't.
    /// </summary>
    /// <param name="path"></param>
    /// <returns></returns>
    static Assembly LoadPlugIn(string path)
    {
#if NETFRAMEWORK
        return Assembly.LoadFrom(path);
#else
        return new PlugInLoadContext(Path.GetDirectoryName(path)).LoadFromAssemblyPath(path);
#endif
    }

#if !NETFRAMEWORK

    /// <summary>
    /// Loads assemblies from a folder.
    /// </summary>
    /// <param name="directory"></param>
    sealed class PlugInLoadContext(string directory) : System.Runtime.Loader.AssemblyLoadContext("plug-in")
    {

        /// <inheritdoc />
        protected override Assembly Load(AssemblyName assemblyName)
        {
            var path = Path.Combine(directory, assemblyName.Name + ".dll");
            return File.Exists(path) ? LoadFromAssemblyPath(path) : null;
        }

    }

#endif

    /// <summary>
    /// Several threads can be the first to read the annotations of a class and its members.
    /// </summary>
    [TestMethod]
    public void ThreadsReadSameAnnotations()
    {
        const int Threads = 6;

        for (int round = 0; round < 25; round++)
        {
            var c = GetClass(ClassOrigin.ClassLoader, round % 2 == 0 ? "Members" : "WithTypeAnnotations");
            Func<object>[] readers =
            [
                () => Describe(c.getAnnotations()),
                () => string.Join(", ", c.getDeclaredFields().OrderBy(i => i.getName(), StringComparer.Ordinal).Select(i => Describe(i.getAnnotations()))),
                () => string.Join(", ", c.getDeclaredMethods().OrderBy(i => i.getName(), StringComparer.Ordinal).ThenBy(i => i.getParameterCount()).Select(i => Describe(i.getAnnotations()) + Describe(i.getParameterAnnotations()))),
                () => Describe(c.getAnnotatedSuperclass().getAnnotations()),
            ];

            using var start = new Barrier(Threads);
            var tasks = Enumerable.Range(0, Threads).Select(thread => Task.Factory.StartNew(() =>
            {
                start.SignalAndWait();

                // each thread starts with something else
                var texts = new object[readers.Length];
                for (int i = 0; i < readers.Length; i++)
                    texts[(thread + i) % readers.Length] = readers[(thread + i) % readers.Length]();

                return texts;
            }, TaskCreationOptions.LongRunning)).ToArray();

            Task.WaitAll(tasks, TimeSpan.FromMinutes(1)).Should().BeTrue();
            foreach (var task in tasks)
                task.Result.Should().Equal(readers.Select(i => i()));
        }
    }

}
