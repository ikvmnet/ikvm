using System.Reflection;
using System.Reflection.Emit;

using FluentAssertions;

using IKVM.Java.Tests.Util;
using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests that the runtime finds the Java type of a class that it is still finishing. Other threads can use such a class as soon as .NET has created it.
/// </summary>
[TestClass]
public class JavaTypeLookupTests
{

    const string ClassName = "JavaTypeLookupTest";

    /// <summary>
    /// The Java type is found without the table in which the runtime puts it at the end.
    /// </summary>
    [TestMethod]
    public void FindsTypeOfCompiledClass()
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, $"public class {ClassName} {{ }}")]);
        compiler.Compile();
        var clazz = compiler.GetClass(ClassName);
        var type = global::ikvm.runtime.Util.getRuntimeTypeFromClass(clazz);

        JVM.Context.DynamicClassLoaderFactory.FindJavaType(type).Should().BeSameAs(RuntimeJavaType.FromClass(clazz));
    }

    /// <summary>
    /// Classes that the runtime hasn't compiled have no Java type there, even if they have the name of one that it has.
    /// </summary>
    [TestMethod]
    public void DoesntFindOtherTypes()
    {
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit(ClassName, $"public class {ClassName} {{ }}")]);
        compiler.Compile();
        var name = global::ikvm.runtime.Util.getRuntimeTypeFromClass(compiler.GetClass(ClassName)).FullName;
        var module = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(ClassName), AssemblyBuilderAccess.Run).DefineDynamicModule("module");

        JVM.Context.DynamicClassLoaderFactory.FindJavaType(module.DefineType(name).CreateType()).Should().BeNull();
        JVM.Context.DynamicClassLoaderFactory.FindJavaType(typeof(string)).Should().BeNull();
    }

}
