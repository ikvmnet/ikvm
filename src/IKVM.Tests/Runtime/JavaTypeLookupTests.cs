using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Threading;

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

    /// <summary>
    /// The classes of each class loader can be in a module of their own. .NET 10 can give a wrong answer about the attributes of a module while other threads make array
    /// types of its types. The runtime would take a class of Java for one of .NET then.
    /// </summary>
    [TestMethod]
    public void FindsTypeWhileOtherThreadsMakeArrayTypes()
    {
        const int count = 60;

        var compiler = new InMemoryCompiler(Enumerable.Range(0, count).Select(number => new InMemoryCodeUnit(ClassName + number, $"public class {ClassName}{number} {{ }}")).ToArray());
        compiler.Compile();

        // where classes stay, all class loaders share one module, and .NET doesn't make the mistake
        var rounds = Unloading.IsSupported ? 50 : 5;
        for (int n = 0; n < rounds; n++)
        {
            var loader = new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), compiler);
            var types = Enumerable.Range(0, count).Select(number => global::ikvm.runtime.Util.getRuntimeTypeFromClass(loader.loadClass(ClassName + number))).ToArray();
            var found = new RuntimeJavaType[count];

            // each of the first four threads looks for some of the types, the others make array types of all
            using var start = new Barrier(8);
            var threads = Enumerable.Range(0, 8).Select(number => new Thread(() =>
            {
                start.SignalAndWait();
                for (int i = 0; i < count; i++)
                {
                    if (number >= 4)
                        types[i].MakeArrayType();
                    else if (i % 4 == number)
                        found[i] = JVM.Context.DynamicClassLoaderFactory.FindJavaType(types[i]);
                }
            })).ToArray();

            foreach (var thread in threads)
                thread.Start();
            foreach (var thread in threads)
                thread.Join();

            found.Should().NotContainNulls();
        }
    }

}
