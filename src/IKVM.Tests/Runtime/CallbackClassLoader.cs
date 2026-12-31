using System;

using IKVM.Java.Tests.Util;

using java.lang;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Class loader for compiled classes that runs an action before it defines a certain one.
/// </summary>
/// <param name="compiler">The compiler with the classes.</param>
/// <param name="className">The name of the class.</param>
/// <param name="callback">The action.</param>
class CallbackClassLoader(InMemoryCompiler compiler, string className, Action callback) : ClassLoader
{

    /// <inheritdoc />
    protected override Class findClass(string name)
    {
        if (name == className)
            callback();

        // the action can have loaded the class itself
        if (findLoadedClass(name) is { } loaded)
            return loaded;

        var bytes = compiler.GetClassBytes(name);
        return defineClass(name, bytes, 0, bytes.Length);
    }

    /// <summary>
    /// Calls the static method <c>run</c> of a class, which returns an <c>int</c>.
    /// </summary>
    /// <param name="name">The name of the class.</param>
    /// <returns>The result.</returns>
    public int Run(string name)
    {
        return ((Integer)loadClass(name).getMethod("run").invoke(null)).intValue();
    }

}
