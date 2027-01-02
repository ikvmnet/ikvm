using System;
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

using AnnotationType = sun.reflect.annotation.AnnotationType;

namespace IKVM.Tests.Java.sun.reflect.annotation;

/// <summary>
/// Annotation types can annotate each other. Before the annotations of a class can be read, the runtime needs to know the
/// retention of their types, and that is an annotation, too. An endless recursion there ends the process. It also has to tell
/// the members of an annotation type from the methods that javac adds for lambdas.
/// </summary>
[TestClass]
public class AnnotationTypeTests
{

    /// <summary>
    /// The package of the test classes, with a dot at the end.
    /// </summary>
    const string Package = "ikvm.tests.java.sun.reflect.annotation.";

    /// <summary>
    /// The name of the class that the test classes are nested in.
    /// </summary>
    const string TestClassesName = Package + "AnnotationTypeTestClasses";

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
        using var source = new StreamReader(typeof(AnnotationTypeTests).Assembly.GetManifestResourceStream("IKVM.Tests.Java.sun.reflect.annotation.AnnotationTypeTestClasses.java"));
        testClasses = Compile((TestClassesName, source.ReadToEnd()));

        if (TestImporter.IsSupported)
        {
            var jar = Path.Combine(CreateDirectory(), "AnnotationTypeTestClasses.jar");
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
    /// Gets classes that are nested in AnnotationTypeTestClasses. Those of a class loader are new each time.
    /// </summary>
    /// <param name="origin"></param>
    /// <param name="names"></param>
    /// <returns></returns>
    static global::java.lang.Class[] GetClasses(ClassOrigin origin, params string[] names)
    {
        if (origin == ClassOrigin.Importer && testAssembly == null)
            Assert.Inconclusive("There is no ikvmc for this platform.");

        var loader = origin == ClassOrigin.Importer ? ((global::java.lang.Class)testAssembly.GetType(TestClassesName, true)).getClassLoader() : new CompiledClassLoader(testClasses);
        return names.Select(i => loader.loadClass($"{TestClassesName}${i}")).ToArray();
    }

    /// <summary>
    /// Describes annotations by their type and values, such as "Retention(RUNTIME)".
    /// </summary>
    /// <remarks>
    /// Only the abstract methods of the type have a value. The one that javac adds for a lambda is static.
    /// </remarks>
    /// <param name="annotations"></param>
    /// <returns></returns>
    static string[] Describe(Annotation[] annotations)
    {
        return annotations.Select(i => $"{i.annotationType().getSimpleName()}({string.Join(", ", i.annotationType().getDeclaredMethods().Where(m => Modifier.isAbstract(m.getModifiers())).Select(m => DescribeValue(m.invoke(i))))})").ToArray();
    }

    /// <summary>
    /// Describes the value of an annotation.
    /// </summary>
    /// <param name="value"></param>
    /// <returns></returns>
    static string DescribeValue(object value)
    {
        return value is Annotation[] annotations ? string.Join(", ", Describe(annotations)) : value.ToString();
    }

    /// <summary>
    /// Two annotation types can annotate each other.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void CanAnnotateEachOther(ClassOrigin origin)
    {
        var classes = GetClasses(origin, "PingUser", "Ping", "Pong");
        Describe(classes[0].getAnnotations()).Should().Equal("Ping(default of Ping)");
        Describe(classes[1].getAnnotations()).Should().BeEquivalentTo("Pong(Ping)", "Retention(RUNTIME)");
        Describe(classes[2].getAnnotations()).Should().BeEquivalentTo("Ping(Pong)", "Retention(RUNTIME)");
    }

    /// <summary>
    /// The cycle can have more than two annotation types.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void CanAnnotateEachOtherInLongerCycle(ClassOrigin origin)
    {
        var classes = GetClasses(origin, "FirstUser", "First", "Second", "Third");
        Describe(classes[0].getAnnotations()).Should().Equal("First(FirstUser)");
        Describe(classes[1].getAnnotations()).Should().BeEquivalentTo("Second(First)", "Retention(RUNTIME)");
        Describe(classes[2].getAnnotations()).Should().BeEquivalentTo("Third(Second)", "Retention(RUNTIME)");
        Describe(classes[3].getAnnotations()).Should().BeEquivalentTo("First(Third)", "Retention(RUNTIME)");
    }

    /// <summary>
    /// An annotation type can annotate itself.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void CanAnnotateItself(ClassOrigin origin)
    {
        var classes = GetClasses(origin, "SelfUser", "Self");
        Describe(classes[0].getAnnotations()).Should().Equal("Self(SelfUser)");
        Describe(classes[1].getAnnotations()).Should().BeEquivalentTo("Self(Self)", "Retention(RUNTIME)");
    }

    /// <summary>
    /// A repeatable annotation type and its container can annotate each other.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void CanAnnotateItsContainer(ClassOrigin origin)
    {
        var classes = GetClasses(origin, "EntryUser", "Entry", "Entries");
        Describe(classes[0].getAnnotationsByType(classes[1])).Should().Equal("Entry(1)", "Entry(2)");
        Describe(classes[1].getAnnotationsByType(classes[1])).Should().Equal("Entry(Entry)");
        Describe(classes[2].getAnnotationsByType(classes[1])).Should().Equal("Entry(Entries)");
    }

    /// <summary>
    /// When ikvmc can't find an annotation type, it keeps the annotation in the form of the class file. That is so for
    /// both types if each is compiled without the other.
    /// </summary>
    /// <returns></returns>
    [TestMethod]
    public async Task CanAnnotateEachOtherAcrossAssemblies()
    {
        if (TestImporter.IsSupported == false)
            Assert.Inconclusive("There is no ikvmc for this platform.");

        var classes = Compile(
            (Package + "Left", """
                package ikvm.tests.java.sun.reflect.annotation;

                import java.lang.annotation.*;

                @Right("Left")
                @Retention(RetentionPolicy.RUNTIME)
                public @interface Left {

                    String value();

                }
                """),
            (Package + "Right", """
                package ikvm.tests.java.sun.reflect.annotation;

                import java.lang.annotation.*;

                @Left("Right")
                @Retention(RetentionPolicy.RUNTIME)
                public @interface Right {

                    String value();

                }
                """));

        var directory = CreateDirectory();
        var assemblies = await Task.WhenAll(new[] { "Left", "Right" }.Select(name =>
        {
            var file = Path.Combine(directory, name + ".class");
            File.WriteAllBytes(file, classes.GetClassBytes(Package + name));

            // this class loader looks for a class in all assemblies, so each type finds the other one at run time
            return TestImporter.ImportAsync(TestContext, file, "ikvm.runtime.AppDomainAssemblyClassLoader");
        }));

        Describe(((global::java.lang.Class)assemblies[0].GetType(Package + "Left", true)).getAnnotations()).Should().BeEquivalentTo("Right(Left)", "Retention(RUNTIME)");
        Describe(((global::java.lang.Class)assemblies[1].GetType(Package + "Right", true)).getAnnotations()).Should().BeEquivalentTo("Left(Right)", "Retention(RUNTIME)");
    }

    /// <summary>
    /// A class inherits the annotations of its base class whose type is annotated with <see cref="Inherited"/>.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void KnowsWhatIsInherited(ClassOrigin origin)
    {
        var classes = GetClasses(origin, "Derived", "Base", "PassedOn", "NotPassedOn");
        Describe(classes[0].getAnnotations()).Should().Equal("PassedOn(Base)");
        Describe(classes[0].getDeclaredAnnotations()).Should().BeEmpty();
        Describe(classes[1].getAnnotations()).Should().BeEquivalentTo("PassedOn(Base)", "NotPassedOn(Base)");

        AnnotationType.getInstance(classes[2]).isInherited().Should().BeTrue();
        AnnotationType.getInstance(classes[3]).isInherited().Should().BeFalse();
    }

    /// <summary>
    /// Every retention policy is known, and annotations are only there if their type is kept at run time.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void KnowsRetention(ClassOrigin origin)
    {
        var classes = GetClasses(origin, "RetentionUser", "KeptAtRunTime", "KeptInClassFile", "KeptInSource", "WithoutRetention");
        Describe(classes[0].getAnnotations()).Should().Equal("KeptAtRunTime()");
        classes.Skip(1).Select(i => AnnotationType.getInstance(i).retention()).Should().Equal(RetentionPolicy.RUNTIME, RetentionPolicy.CLASS, RetentionPolicy.SOURCE, RetentionPolicy.CLASS);
    }

    /// <summary>
    /// The annotation of a .NET attribute is kept at run time and isn't inherited, although the attribute can be.
    /// </summary>
    [TestMethod]
    public void KnowsRetentionOfAttribute()
    {
        var type = AnnotationType.getInstance(global::java.lang.Class.forName("cli.System.ObsoleteAttribute$Annotation"));
        type.retention().Should().Be(RetentionPolicy.RUNTIME);
        type.isInherited().Should().BeFalse();
    }

    /// <summary>
    /// The annotations of a class, and those that a derived class inherits, can be read if the type of one has a constant with a
    /// lambda, with or without a parameter.
    /// </summary>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void CanHaveLambda(ClassOrigin origin)
    {
        var classes = GetClasses(origin, "LambdaUser", "LambdaUserWithValues", "DerivedLambdaUser");
        Describe(classes[0].getAnnotations()).Should().BeEquivalentTo("LambdaWithParameter(default of LambdaWithParameter)", "LambdaWithoutParameter(default of LambdaWithoutParameter)");
        Describe(classes[1].getAnnotations()).Should().BeEquivalentTo("LambdaWithParameter(LambdaUserWithValues)", "LambdaWithoutParameter(LambdaUserWithValues)");
        Describe(classes[2].getAnnotations()).Should().Equal("LambdaWithParameter(default of LambdaWithParameter)");
    }

    /// <summary>
    /// The method that javac adds to an annotation type for a lambda isn't one of its members.
    /// </summary>
    /// <param name="origin"></param>
    /// <param name="name"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader, "LambdaWithParameter")]
    [DataRow(ClassOrigin.ClassLoader, "LambdaWithoutParameter")]
    [DataRow(ClassOrigin.Importer, "LambdaWithParameter")]
    [DataRow(ClassOrigin.Importer, "LambdaWithoutParameter")]
    public void KnowsMembersOfTypeWithLambda(ClassOrigin origin, string name)
    {
        var type = GetClasses(origin, name)[0];
        type.getDeclaredMethods().Should().HaveCount(2);

        var annotationType = AnnotationType.getInstance(type);
        annotationType.members().keySet().toArray().Should().Equal("value");
        annotationType.memberTypes().keySet().toArray().Should().Equal("value");
        annotationType.memberDefaults().get("value").Should().Be("default of " + name);
    }

    /// <summary>
    /// The annotation of a .NET attribute has members, although there are no methods in .NET for them.
    /// </summary>
    [TestMethod]
    public void KnowsMembersOfAttribute()
    {
        var type = AnnotationType.getInstance(global::java.lang.Class.forName("cli.System.ObsoleteAttribute$Annotation"));
        type.members().containsKey("value").Should().BeTrue();
        type.memberDefaults().get("value").Should().Be("");
    }

    /// <summary>
    /// The retention that counts is the one an annotation type has when the program runs, not the one it had when the
    /// class was compiled.
    /// </summary>
    [TestMethod]
    public void HidesAnnotationsThatAreNoLongerKept()
    {
        const string Code = "import java.lang.annotation.*; @Changed @Retention(RetentionPolicy.{0}) public @interface Changed {{ }}";
        var before = Compile(("Changed", string.Format(Code, "RUNTIME")), ("ChangedUser", "@Changed public class ChangedUser { }"));
        var after = Compile(("Changed", string.Format(Code, "CLASS")));
        Describe(new CompiledClassLoader(before).loadClass("ChangedUser").getAnnotations()).Should().Equal("Changed()");

        var loader = new Runtime.ByteArrayClassLoader();
        var changed = loader.Define("Changed", after.GetClassBytes("Changed"));
        var user = loader.Define("ChangedUser", before.GetClassBytes("ChangedUser"));
        user.getAnnotations().Should().BeEmpty();
        Describe(changed.getAnnotations()).Should().Equal("Retention(CLASS)");
    }

    /// <summary>
    /// An annotation type can be used although another annotation on it can't be read any more, here because of an enum
    /// constant that is gone.
    /// </summary>
    [TestMethod]
    public void IgnoresOtherAnnotationsOfAnnotationType()
    {
        var before = Compile(
            ("Color", "public enum Color { RED, GREEN }"),
            ("Colored", "import java.lang.annotation.*; @Retention(RetentionPolicy.RUNTIME) public @interface Colored { Color value(); }"),
            ("Useful", "import java.lang.annotation.*; @Colored(Color.RED) @Retention(RetentionPolicy.RUNTIME) public @interface Useful { }"),
            ("UsefulUser", "@Useful public class UsefulUser { }"));
        var after = Compile(("Color", "public enum Color { GREEN }"));

        var loader = new Runtime.ByteArrayClassLoader();
        loader.Define("Color", after.GetClassBytes("Color"));
        loader.Define("Colored", before.GetClassBytes("Colored"));
        loader.Define("Useful", before.GetClassBytes("Useful"));
        var user = loader.Define("UsefulUser", before.GetClassBytes("UsefulUser"));
        Describe(user.getAnnotations()).Should().Equal("Useful()");
    }

    /// <summary>
    /// All threads get the same objects, also if they are the first to ask and start at different places of a cycle.
    /// </summary>
    /// <remarks>
    /// The classes, and the proxy classes of their annotations, are compiled before the threads start. On .NET Framework it
    /// fails now and then when several threads compile classes at the same time, whatever classes these are.
    /// </remarks>
    /// <param name="origin"></param>
    [TestMethod]
    [DataRow(ClassOrigin.ClassLoader)]
    [DataRow(ClassOrigin.Importer)]
    public void ThreadsGetSameObjects(ClassOrigin origin)
    {
        const int Threads = 6;

        // the classes of an assembly are new only once
        for (int round = 0; round < (origin == ClassOrigin.ClassLoader ? 25 : 1); round++)
        {
            var classes = GetClasses(origin, "First", "Second", "Third");
            foreach (var type in classes.Append((global::java.lang.Class)typeof(Retention)))
                Proxy.getProxyClass(type.getClassLoader(), type).getConstructors();

            using var start = new Barrier(Threads);

            var tasks = Enumerable.Range(0, Threads).Select(thread => Task.Factory.StartNew(() =>
            {
                var objects = new object[classes.Length][];
                start.SignalAndWait();

                for (int i = 0; i < classes.Length; i++)
                {
                    var n = (thread + i) % classes.Length;
                    objects[n] = [.. classes[n].getAnnotations(), AnnotationType.getInstance(classes[n])];
                }

                return objects.SelectMany(i => i).ToArray();
            }, TaskCreationOptions.LongRunning)).ToArray();

            Task.WaitAll(tasks, TimeSpan.FromMinutes(1)).Should().BeTrue();
            tasks[0].Result.Should().HaveCount(9);
            foreach (var task in tasks)
                task.Result.Should().Equal(tasks[0].Result, ReferenceEquals);
        }
    }

}
