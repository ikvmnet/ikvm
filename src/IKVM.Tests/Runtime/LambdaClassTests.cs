using System.Linq;
using System.Threading;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests that <c>Object.getClass()</c> finds the class of a lambda, which the runtime has to recognize by its .NET type.
/// </summary>
[TestClass]
public class LambdaClassTests
{

    /// <summary>
    /// The classes of each class loader can be in a module of their own. .NET 10 can give a wrong answer about the attributes
    /// of a module while other threads make array types of its types, and then a lambda had the class java.lang.Object for good.
    /// </summary>
    [TestMethod]
    public void LambdaHasClassOfItsOwnWhileOtherThreadsMakeArrayTypes()
    {
        const int count = 60;

        var lambdas = string.Join(", ", Enumerable.Repeat("() -> { }", count));
        var compiler = new InMemoryCompiler([new InMemoryCodeUnit("Lambdas", $"public class Lambdas {{ public static Object[] make() {{ return new Runnable[] {{ {lambdas} }}; }} }}")]);
        compiler.Compile();

        // where classes stay, all class loaders share one module, and .NET doesn't make the mistake
        var rounds = Unloading.IsSupported ? 50 : 5;
        for (int n = 0; n < rounds; n++)
        {
            var loader = new CompiledClassLoader(java.lang.ClassLoader.getSystemClassLoader(), compiler);
            var objects = (object[])loader.loadClass("Lambdas").getMethod("make").invoke(null);
            var names = new string[count];

            // each of the first four threads asks for the classes of some of the lambdas, the others make array types of all
            using var start = new Barrier(8);
            var threads = Enumerable.Range(0, 8).Select(number => new Thread(() =>
            {
                start.SignalAndWait();
                for (int i = 0; i < count; i++)
                {
                    if (number >= 4)
                        objects[i].GetType().MakeArrayType();
                    else if (i % 4 == number)
                        names[i] = ikvm.runtime.Util.getClassFromObject(objects[i]).getName();
                }
            })).ToArray();

            foreach (var thread in threads)
                thread.Start();
            foreach (var thread in threads)
                thread.Join();

            names.Should().AllSatisfy(name => name.Should().StartWith("Lambdas$$Lambda$"));
        }
    }

}
