using System;
using System.IO;
using System.IO.Compression;
using System.Linq;

using com.sun.tools.javac.api;
using com.sun.tools.javadoc.api;

using FluentAssertions;

using Microsoft.VisualStudio.TestTools.UnitTesting;

using ClassNotFoundException = java.lang.ClassNotFoundException;
using File = java.io.File;
using JavaClass = java.lang.Class;
using JavaCollections = java.util.Collections;
using StandardLocation = javax.tools.StandardLocation;
using ToolProvider = javax.tools.ToolProvider;
using Trees = com.sun.source.util.Trees;
using URLClassLoader = java.net.URLClassLoader;

namespace IKVM.Tests.Java.javax.tools;

/// <summary>
/// Tests for how programs find the tools of the JDK. As in other JDKs they are not boot classes, <see cref="ToolProvider"/>
/// gets them from the <c>lib/tools.jar</c> of the image. Its classes stand for those of the assembly IKVM.Java.Tools.
/// </summary>
[TestClass]
public class ToolProviderTests
{

    /// <summary>
    /// The compiler is an instance of the class that .NET code sees.
    /// </summary>
    [TestMethod]
    public void CanGetSystemJavaCompiler()
    {
        ToolProvider.getSystemJavaCompiler().Should().BeOfType<JavacTool>();
    }

    /// <summary>
    /// The same is true for javadoc.
    /// </summary>
    [TestMethod]
    public void CanGetSystemDocumentationTool()
    {
        ToolProvider.getSystemDocumentationTool().Should().BeOfType<JavadocTool>();
    }

    /// <summary>
    /// The class loader exists, because the tools do, and finds them.
    /// </summary>
    [TestMethod]
    public void CanLoadToolWithSystemToolClassLoader()
    {
        var loader = ToolProvider.getSystemToolClassLoader();
        loader.Should().NotBeNull();
        loader.loadClass("com.sun.tools.javac.Main").getClassLoader().Should().BeSameAs(loader);
    }

    /// <summary>
    /// Programs that open <c>tools.jar</c> themselves get the classes of the assembly, whichever they ask for.
    /// </summary>
    [TestMethod]
    public void CanLoadEveryClassFromToolsJar()
    {
        var path = Path.Combine(global::java.lang.System.getProperty("java.home"), "lib", "tools.jar");
        var expected = ((JavaClass)typeof(JavacTool)).getClassLoader();

        using var jar = ZipFile.OpenRead(path);
        using var loader = new URLClassLoader([new File(path).toURI().toURL()], null);
        foreach (var name in jar.Entries.Select(i => i.FullName).Where(i => i.EndsWith(".class")))
            loader.loadClass(name.Substring(0, name.Length - ".class".Length).Replace('/', '.')).getClassLoader().Should().BeSameAs(expected, name);
    }

    /// <summary>
    /// An annotation processor finds the classes of the compiler, such as those of the package <c>com.sun.source</c>.
    /// </summary>
    [TestMethod]
    public void CanLoadClassesOfCompilerFromAnnotationProcessor()
    {
        var files = ToolProvider.getSystemJavaCompiler().getStandardFileManager(null, null, null);
        files.setLocation(StandardLocation.ANNOTATION_PROCESSOR_PATH, JavaCollections.singleton(new File(Path.GetTempPath())));
        files.getClassLoader(StandardLocation.ANNOTATION_PROCESSOR_PATH).loadClass("com.sun.source.util.Trees").Should().BeSameAs((JavaClass)typeof(Trees));
    }

    /// <summary>
    /// Classes from <c>tools.jar</c> are not boot classes.
    /// </summary>
    /// <param name="name"></param>
    [TestMethod]
    [DataRow("com.sun.codemodel.internal.JCodeModel")]
    [DataRow("com.sun.source.tree.Tree")]
    [DataRow("com.sun.tools.internal.jxc.SchemaGenerator")]
    [DataRow("com.sun.tools.internal.ws.WsGen")]
    [DataRow("com.sun.tools.javac.Main")]
    [DataRow("org.relaxng.datatype.helpers.DatatypeLibraryLoader")]
    [DataRow("sun.rmi.rmic.Main")]
    [DataRow("sun.rmi.rmic.iiop.StubGenerator")]
    [DataRow("sun.tools.javac.Main")]
    public void ToolShouldNotBeBootClass(string name)
    {
        FluentActions.Invoking(() => JavaClass.forName(name, false, null)).Should().Throw<ClassNotFoundException>();
    }

    /// <summary>
    /// Classes from <c>rt.jar</c> are boot classes, also where their names look like those of a tool.
    /// </summary>
    /// <param name="name"></param>
    [TestMethod]
    [DataRow("com.sun.istack.internal.NotNull")]
    [DataRow("com.sun.xml.internal.ws.api.WSService")]
    [DataRow("java.lang.String")]
    [DataRow("javax.tools.ToolProvider")]
    [DataRow("sun.rmi.server.UnicastRef")]
    [DataRow("sun.security.tools.keytool.Main")]
    [DataRow("sun.tools.jar.Main")]
    public void BootClassShouldHaveNoClassLoader(string name)
    {
        JavaClass.forName(name, false, null).getClassLoader().Should().BeNull();
    }

}
