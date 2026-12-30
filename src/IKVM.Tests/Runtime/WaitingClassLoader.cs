using System;
using System.Threading;

using java.lang;

namespace IKVM.Tests.Runtime;

/// <summary>
/// Class loader that lets the threads that ask it for a certain class wait for each other.
/// </summary>
/// <param name="awaitedClass">The name of the class.</param>
/// <param name="threads">The number of threads that have to ask for the class until all of them get it.</param>
class WaitingClassLoader(string awaitedClass, int threads) : ClassLoader
{

    /// <summary>
    /// The number of threads that have asked for the class.
    /// </summary>
    int asked;

    /// <summary>
    /// Defines a class.
    /// </summary>
    /// <param name="name">The name of the class.</param>
    /// <param name="bytes">The class file.</param>
    /// <returns>The class.</returns>
    public Class Define(string name, byte[] bytes)
    {
        return defineClass(name, bytes, 0, bytes.Length);
    }

    /// <inheritdoc />
    protected override Class loadClass(string name, bool resolve)
    {
        if (name == awaitedClass)
        {
            // the caller has locked the class loader, which Wait releases so that the others can get here
            asked++;
            Monitor.PulseAll(this);

            // gives up after a while, since threads that don't load the class never get here
            while (asked < threads && Monitor.Wait(this, TimeSpan.FromSeconds(5)))
                continue;
        }

        return base.loadClass(name, resolve);
    }

}
