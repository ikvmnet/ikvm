using IKVM.Java.Tests.Util;

namespace IKVM.Tests.Util;

/// <summary>
/// Defines the classes that an <see cref="InMemoryCompiler"/> has compiled. Every instance defines them anew, so nothing
/// has used them before.
/// </summary>
/// <param name="compiler"></param>
sealed class CompiledClassLoader(InMemoryCompiler compiler) : java.lang.ClassLoader
{

    /// <inheritdoc />
    protected override java.lang.Class findClass(string name)
    {
        var bytes = compiler.GetClassBytes(name);
        return defineClass(name, bytes, 0, bytes.Length);
    }

}
