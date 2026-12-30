using System.Linq;
using System.Threading;

using FluentAssertions;

using IKVM.Runtime;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests for <see cref="DynamicClassLoaderFactory"/>.
/// </summary>
[TestClass]
public class DynamicClassLoaderFactoryTests
{

    /// <summary>
    /// The classes that stay are in the same assembly and rely on that when they use each other, so there must be only one,
    /// even if several threads need it for the first time at the same moment.
    /// </summary>
    [TestMethod]
    public void ClassesThatStayShareOneAssembly()
    {
        var system = JVM.Context.ClassLoaderFactory.GetClassLoaderWrapper(java.lang.ClassLoader.getSystemClassLoader());

        for (int n = 0; n < 5; n++)
        {
            var factory = new DynamicClassLoaderFactory(JVM.Context);
            var found = new DynamicClassLoader[4];

            using var start = new Barrier(found.Length);
            var threads = Enumerable.Range(0, found.Length).Select(i => new Thread(() =>
            {
                start.SignalAndWait();
                found[i] = factory.GetOrCreate(system);
            })).ToArray();

            foreach (var thread in threads)
                thread.Start();
            foreach (var thread in threads)
                thread.Join();

            found[0].Should().NotBeNull();
            found.Should().AllSatisfy(i => i.Should().BeSameAs(found[0]));
        }
    }

}
