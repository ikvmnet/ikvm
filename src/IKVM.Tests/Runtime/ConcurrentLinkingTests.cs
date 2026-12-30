using System.Linq;
using System.Threading;
using System.Threading.Tasks;

using FluentAssertions;

using IKVM.Java.Tests.Util;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Tests that several threads can be the first to use the same class.
/// </summary>
[TestClass]
public class ConcurrentLinkingTests
{

    /// <summary>
    /// The first thread that is done decides how the methods of a class are compiled. So none may go ahead without the classes that the others are still loading.
    /// </summary>
    /// <returns>A task that ends with the test.</returns>
    [TestMethod]
    public async Task EveryThreadLoadsReferencedClasses()
    {
        const int threads = 3;

        var compiler = new InMemoryCompiler([new InMemoryCodeUnit("Note", @"public @interface Note { String value() default ""text""; }")]);
        compiler.Compile();

        var note = new WaitingClassLoader("java.lang.String", threads).Define("Note", compiler.GetClassBytes("Note"));
        var values = await Task.WhenAll(Enumerable.Range(0, threads).Select(_ => Task.Factory.StartNew(() => note.getMethod("value").getDefaultValue(), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default)));

        // without the class String, the runtime takes the value for an annotation
        values.Should().Equal("text", "text", "text");
    }

}
