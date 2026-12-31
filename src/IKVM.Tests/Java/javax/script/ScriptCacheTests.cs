using FluentAssertions;

using IKVM.Tests.Runtime;

using java.util.concurrent.atomic;

using javax.script;

using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IKVM.Tests.Java.javax.script;

/// <summary>
/// Tests the cache of the script engine. It has soft references to the classes that it has compiled for the scripts.
/// </summary>
[TestClass]
public class ScriptCacheTests
{

    /// <summary>
    /// A script that is evaluated again after a few garbage collections isn't compiled again.
    /// </summary>
    [TestMethod]
    public void ScriptIsNotCompiledAgainAfterCollection()
    {
        var field = ((global::java.lang.Class)typeof(jdk.nashorn.@internal.codegen.Compiler)).getDeclaredField("COMPILATION_ID");
        field.setAccessible(true);
        var compilations = (AtomicInteger)field.get(null);

        var engine = new ScriptEngineManager().getEngineByName("nashorn");
        engine.eval("var s = 'compiled'; s + ' once'").ToString().Should().Be("compiled once");
        var before = compilations.get();

        for (int n = 0; n < 5; n++)
            Unloading.Collect();

        engine.eval("var s = 'compiled'; s + ' once'").ToString().Should().Be("compiled once");
        compilations.get().Should().Be(before);
    }

}
